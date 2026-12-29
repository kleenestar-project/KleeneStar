using System.Net;
using System.Text.RegularExpressions;

namespace KleeneStar.Test.Fixture
{
    /// <summary>
    /// Reads markup the way the content security policy judges it: which parts of it would a
    /// browser refuse to run or load.
    /// </summary>
    public static partial class PolicyMarkup
    {
        private static readonly HashSet<string> _framing = new(["iframe", "object", "embed", "script", "link", "form", "base"], StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Finds what the policy blocks in a piece of markup.
        /// </summary>
        /// <param name="html">The markup.</param>
        /// <param name="nonce">The nonce the policy of the same answer announces, or null for none.</param>
        /// <param name="page">The absolute address the markup is shown under.</param>
        /// <returns>One description per violation.</returns>
        public static IEnumerable<string> Violations(string html, string nonce, Uri page)
        {
            foreach (var (tag, attributes) in Elements(html))
            {
                foreach (var (name, value) in attributes)
                {
                    if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"<{tag} {name}>: a script in an attribute";
                    }

                    if (Regex.Replace(value, @"\s", string.Empty).StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"<{tag} {name}>: a script as an address";
                    }
                }

                var source = Address(tag, attributes);

                if (tag == "script" && (source is null || source.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
                {
                    // a block of data is never run, so the policy does not ask it for a nonce
                    if (attributes.GetValueOrDefault("type") != "application/json" && (nonce is null || attributes.GetValueOrDefault("nonce") != nonce))
                    {
                        yield return "<script>: inline without the nonce of the answer";
                    }
                }
                else if (source is not null && Uri.TryCreate(page, source, out var address) && address.Scheme is "http" or "https"
                    && address.Authority != page.Authority
                    && (_framing.Contains(tag) || address.Scheme == "http"))
                {
                    yield return $"<{tag}>: loads {address} from another origin";
                }
            }
        }

        /// <summary>
        /// Finds the addresses of the own host a page leads to.
        /// </summary>
        /// <param name="html">The markup of the page.</param>
        /// <param name="page">The absolute address of the page.</param>
        /// <returns>The addresses without their fragment.</returns>
        public static IEnumerable<Uri> Links(string html, Uri page)
        {
            foreach (var (tag, attributes) in Elements(html))
            {
                foreach (var name in new[] { "href", "data-uri", "data-wx-primary-uri" })
                {
                    if (tag != "link" && attributes.TryGetValue(name, out var value) && Uri.TryCreate(page, value, out var address)
                        && address.Scheme is "http" or "https" && address.Authority == page.Authority)
                    {
                        yield return new Uri(address.GetLeftPart(UriPartial.Query));
                    }
                }
            }
        }

        /// <summary>
        /// Returns what an element loads or submits to.
        /// </summary>
        /// <param name="tag">The name of the element.</param>
        /// <param name="attributes">The attributes of the element.</param>
        /// <returns>The address, or null when the element carries none.</returns>
        private static string Address(string tag, Dictionary<string, string> attributes)
        {
            var value = tag switch
            {
                "script" or "img" or "iframe" or "embed" or "video" or "audio" or "source" => attributes.GetValueOrDefault("src"),
                "object" => attributes.GetValueOrDefault("data"),
                "link" or "base" => attributes.GetValueOrDefault("href"),
                "form" => attributes.GetValueOrDefault("action"),
                _ => null
            };

            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// Splits markup into its opening tags.
        /// </summary>
        /// <param name="html">The markup.</param>
        /// <returns>The name of each element in lower case with its decoded attributes.</returns>
        private static IEnumerable<(string Tag, Dictionary<string, string> Attributes)> Elements(string html)
        {
            foreach (Match element in Tag().Matches(html ?? string.Empty))
            {
                var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (Match attribute in Attribute().Matches(element.Groups["attributes"].Value))
                {
                    attributes.TryAdd(attribute.Groups["name"].Value, WebUtility.HtmlDecode(attribute.Groups["value"].Value.Trim('"', '\'')));
                }

                yield return (element.Groups["tag"].Value.ToLowerInvariant(), attributes);
            }
        }

        /// <summary>
        /// Matches an opening tag; a bracket inside a quoted value does not end it.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("""<(?<tag>[a-zA-Z][a-zA-Z0-9-]*)(?<attributes>(?>[^"'>]+|"[^"]*"|'[^']*')*)>""")]
        private static partial Regex Tag();

        /// <summary>
        /// Matches one attribute with its value, if it has one.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("""(?<name>[^\s"'=/>]+)(?:\s*=\s*(?<value>"[^"]*"|'[^']*'|[^\s"'>]+))?""")]
        private static partial Regex Attribute();
    }
}
