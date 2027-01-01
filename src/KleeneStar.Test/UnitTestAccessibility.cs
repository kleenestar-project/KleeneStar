using KleeneStar.Test.Fixture;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host that the pages of the central flows (sign-in, search, creating
    /// an object, portal) carry what assistive technology relies on. What only a browser shows -
    /// focus, keyboard, contrast - is described in <c>KleeneStar.Core/docs/kleenestar.accessibility.md</c>.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestAccessibility(HostFixture host)
    {
        /// <summary>
        /// Tests that a page names its language and itself, hands out every id once, and brings
        /// the script and the stylesheet that close the gaps of the framework's controls.
        /// </summary>
        /// <param name="path">The address.</param>
        /// <param name="signedIn">Whether the administrator asks.</param>
        [Theory]
        [InlineData("/kleenestar/session", false)]
        [InlineData("/kleenestar", true)]
        [InlineData("/kleenestar/search", true)]
        [InlineData("/kleenestar/issues", true)]
        [InlineData("/kleenestar/documents", true)]
        [InlineData("/kleenestar/objects/add", true)]
        [InlineData("/portal/session", false)]
        [InlineData("/portal", true)]
        [InlineData("/portal/newrequest", true)]
        [InlineData("/portal/mine", true)]
        [InlineData("/portal/services/it-services/knowledge", true)]
        [InlineData("/portal/services/it-services/knowledge/SD-45000", true)]
        [InlineData("/portal/services/it-services/knowledge/SD-45000/share", true)]
        [InlineData("/portal/types/sd-servicerequest/new/software-license", true)]
        public async Task PageIsAccessible(string path, bool signedIn)
        {
            var page = await (signedIn ? host.Administrator : host.Anonymous).GetStringAsync(path, TestContext.Current.CancellationToken);
            var title = Title().Match(page).Groups[1].Value.Trim();

            Assert.Matches("<html[^>]* lang=\"[a-z]{2}", page);
            Assert.NotEmpty(title);
            Assert.NotEqual("Index", title);
            Assert.Equal(2, Bundle().Matches(page).Select(x => x.Value).Distinct().Count());
            Assert.Empty(Id().Matches(page).Select(x => x.Groups[1].Value).GroupBy(x => x).Where(x => x.Count() > 1).Select(x => x.Key));
        }

        /// <summary>
        /// Matches the title of a page.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<title>([^<]*)</title>")]
        private static partial Regex Title();

        /// <summary>
        /// Matches the addresses of the accessibility script and stylesheet.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("assets/(?:css|js)/kleenestar\\.(?:core\\.)?accessibility\\.[0-9a-f]+\\.(?:css|js)")]
        private static partial Regex Bundle();

        /// <summary>
        /// Matches the ids of a page.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<[^>]*\\sid=\"([^\"]+)\"")]
        private static partial Regex Id();
    }
}
