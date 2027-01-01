using KleeneStar.Test.Fixture;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host that every answer carries the security headers and that the
    /// interface gets along with its own content security policy.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestSecurityHeaders(HostFixture host)
    {
        /// <summary>
        /// Tests that pages, api answers, files, redirects and refusals alike carry the headers.
        /// </summary>
        /// <param name="path">The address.</param>
        /// <param name="signedIn">Whether the administrator asks.</param>
        /// <param name="status">The expected status, which shows that the intended answer was tested.</param>
        [Theory]
        [InlineData("/kleenestar", false, HttpStatusCode.OK)]
        [InlineData("/kleenestar", true, HttpStatusCode.OK)]
        [InlineData("/portal", true, HttpStatusCode.OK)]
        [InlineData("/portal", false, HttpStatusCode.Unauthorized)]
        [InlineData("/kleenestar/api/1/workspaces", true, HttpStatusCode.OK)]
        [InlineData("/kleenestar/api/1/workspaces", false, HttpStatusCode.Unauthorized)]
        [InlineData("/kleenestar/settings/tenants", true, HttpStatusCode.OK)]
        [InlineData("/kleenestar/webexpress.webui/assets/js/webexpress.webui.js", false, HttpStatusCode.OK)]
        [InlineData("/", false, HttpStatusCode.Found)]
        [InlineData("/no-such-page", false, HttpStatusCode.NotFound)]
        [InlineData("/health", false, HttpStatusCode.OK)]
        public async Task EveryAnswerCarriesTheHeaders(string path, bool signedIn, HttpStatusCode status)
        {
            using var response = await (signedIn ? host.Administrator : host.Anonymous).GetAsync(path, TestContext.Current.CancellationToken);

            Assert.Equal(status, response.StatusCode);
            AssertHeaders(response);
        }

        /// <summary>
        /// Tests that the policy admits scripts of the own origin and of the answer only, and that
        /// other sites can neither frame a page nor receive its forms.
        /// </summary>
        [Fact]
        public async Task PolicyIsStrict()
        {
            using var response = await host.Anonymous.GetAsync("/kleenestar", TestContext.Current.CancellationToken);

            var policy = Header(response, "Content-Security-Policy").Split(';', StringSplitOptions.TrimEntries)
                .ToDictionary(x => x.Split(' ')[0], x => x.Split(' ')[1..]);

            Assert.Equal(["'self'"], policy["default-src"]);
            Assert.Equal(["'self'", $"'nonce-{Nonce(response)}'"], policy["script-src"]);
            Assert.Equal(["'self'"], policy["frame-ancestors"]);
            Assert.Equal(["'self'"], policy["form-action"]);
            Assert.Equal(["'self'"], policy["base-uri"]);
        }

        /// <summary>
        /// Tests that a browser is told to stay on https, and only over https, where it listens.
        /// </summary>
        /// <param name="path">The address of a page and of an api.</param>
        [Theory]
        [InlineData("/kleenestar")]
        [InlineData("/kleenestar/api/1/workspaces")]
        public async Task TransportSecurityIsAnnouncedOverHttpsOnly(string path)
        {
            using var https = await host.Https.GetAsync(path, TestContext.Current.CancellationToken);
            using var http = await host.Anonymous.GetAsync(path, TestContext.Current.CancellationToken);

            AssertHeaders(https);
            Assert.Equal("max-age=31536000", Header(https, "Strict-Transport-Security"));
            Assert.False(http.Headers.Contains("Strict-Transport-Security"));
        }

        /// <summary>
        /// Follows the links of the interface as the administrator and tests that every page
        /// reached carries the headers and holds nothing its policy would block.
        /// </summary>
        [Fact]
        public async Task PagesObeyThePolicy()
        {
            var problems = new ConcurrentBag<string>();
            var seen = new HashSet<string>();
            var shapes = new Dictionary<string, int>();
            var read = new ConcurrentDictionary<string, int>();
            var next = new List<Uri> { new(host.Administrator.BaseAddress, "/kleenestar"), new(host.Administrator.BaseAddress, "/portal") };

            while (next.Count > 0)
            {
                var found = new ConcurrentBag<Uri>();

                await Parallel.ForEachAsync(next, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = TestContext.Current.CancellationToken }, async (address, token) =>
                {
                    using var response = await host.Administrator.GetAsync(address, token);

                    AssertHeaders(response);

                    if (response.Content.Headers.ContentType?.MediaType != "text/html")
                    {
                        return;
                    }

                    var html = await response.Content.ReadAsStringAsync(token);

                    if (response.IsSuccessStatusCode)
                    {
                        read.AddOrUpdate(Shape(address), 1, (_, count) => count + 1);
                    }

                    foreach (var violation in PolicyMarkup.Violations(html, Nonce(response), address))
                    {
                        problems.Add($"{address.AbsolutePath}: {violation}");
                    }

                    foreach (var link in PolicyMarkup.Links(html, address))
                    {
                        found.Add(link);
                    }
                });

                // the pages of one kind are built alike, so a few of each are enough; the order makes
                // every run choose the same ones
                next = [.. found.DistinctBy(x => x.PathAndQuery).OrderBy(x => x.PathAndQuery, StringComparer.Ordinal)
                    .Where(x => IsPage(x) && seen.Add(x.PathAndQuery) && (shapes[Shape(x)] = shapes.GetValueOrDefault(Shape(x)) + 1) <= 6)];
            }

            Assert.Empty(problems.Distinct().Order());
            Assert.True(read.Count >= 100, $"Only {read.Count} kinds of pages were read, too few to speak for the interface.");
            TestContext.Current.SendDiagnosticMessage($"{read.Values.Sum()} pages of {read.Count} kinds were read.");
        }

        /// <summary>
        /// Tests that the link an administrator is shown for a new password is plain markup: the
        /// dialog inserts the answer into the page, where a script in it would be blocked.
        /// </summary>
        [Fact]
        public async Task PasswordLinkObeysThePolicy()
        {
            using var identities = await host.Administrator.GetFromJsonAsync<JsonDocument>("/kleenestar/api/1/identities", TestContext.Current.CancellationToken);
            var account = identities.RootElement.GetProperty("data").GetProperty("Id").GetString();

            using var response = await host.Administrator.PostAsJsonAsync("/kleenestar/api/1/identities/passwordresets", new { IdentityId = account }, TestContext.Current.CancellationToken);
            using var answer = await response.Content.ReadFromJsonAsync<JsonDocument>(TestContext.Current.CancellationToken);
            var message = answer.RootElement.GetProperty("message").GetString();

            AssertHeaders(response);
            Assert.Contains("/setpassword?token=", message);
            Assert.Empty(PolicyMarkup.Violations(message, null, host.Administrator.BaseAddress));
        }

        /// <summary>
        /// Asserts the headers every answer carries whatever it is.
        /// </summary>
        /// <param name="response">The answer.</param>
        private static void AssertHeaders(HttpResponseMessage response)
        {
            Assert.NotEmpty(Nonce(response));
            Assert.Contains("frame-ancestors 'self'", Header(response, "Content-Security-Policy"));
            Assert.Equal("SAMEORIGIN", Header(response, "X-Frame-Options"));
            Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
            Assert.NotEmpty(Header(response, "Referrer-Policy"));
            Assert.Equal("same-origin", Header(response, "Cross-Origin-Opener-Policy"));
            Assert.NotEmpty(Header(response, "Permissions-Policy"));
        }

        /// <summary>
        /// Reads a header that has to be there once.
        /// </summary>
        /// <param name="response">The answer.</param>
        /// <param name="name">The name of the header.</param>
        /// <returns>The value.</returns>
        private static string Header(HttpResponseMessage response, string name)
        {
            Assert.True(response.Headers.TryGetValues(name, out var values), $"{response.RequestMessage?.RequestUri} ({(int)response.StatusCode}) lacks {name}.");

            return Assert.Single(values);
        }

        /// <summary>
        /// Reads the nonce the policy of an answer announces.
        /// </summary>
        /// <param name="response">The answer.</param>
        /// <returns>The nonce, empty when there is none.</returns>
        private static string Nonce(HttpResponseMessage response)
        {
            return NonceSource().Match(Header(response, "Content-Security-Policy")).Groups[1].Value;
        }

        /// <summary>
        /// Tells whether an address is worth following: a page, not the one that ends the session and
        /// not a route the sitemap of the settings lists with its placeholders.
        /// </summary>
        /// <param name="address">The address.</param>
        /// <returns>True for a page.</returns>
        private static bool IsPage(Uri address)
        {
            return !address.AbsolutePath.Contains("/api/") && !address.AbsolutePath.Contains("/assets/")
                && !address.AbsolutePath.Contains("logout", StringComparison.OrdinalIgnoreCase)
                && !Uri.UnescapeDataString(address.AbsolutePath).Contains("${");
        }

        /// <summary>
        /// Reduces an address to the kind of page it opens.
        /// </summary>
        /// <param name="address">The address.</param>
        /// <returns>The path without ids, workspace keys and object keys.</returns>
        private static string Shape(Uri address)
        {
            return Record().Replace(address.AbsolutePath, "*");
        }

        /// <summary>
        /// Matches the nonce in a policy.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("'nonce-([^']+)'")]
        private static partial Regex NonceSource();

        /// <summary>
        /// Matches an id, a workspace key or an object key in an address.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}|(?<=/)[A-Z][A-Z0-9]*(-[0-9]+)?(?=/|$)")]
        private static partial Regex Record();
    }
}
