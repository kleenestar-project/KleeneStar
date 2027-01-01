using KleeneStar.Test.Fixture;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host that a dialog of the portal shows one icon. The page it loads
    /// names the icon in its head and the script of the dialogs draws it in front of the title, so
    /// a title that brought one of its own would show two.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestDialogIcon(HostFixture host)
    {
        /// <summary>
        /// Tests that the page of a form names its icon once and that the title of the form, which
        /// the dialog takes over, is text only.
        /// </summary>
        /// <param name="path">The address.</param>
        [Theory]
        [InlineData("/portal/types/sd-incident/new")]
        [InlineData("/portal/types/sd-incident/new/software-issue")]
        [InlineData("/portal/types/sd-servicerequest/new/software-license")]
        public async Task FormShowsOneIcon(string path)
        {
            var page = await host.Administrator.GetStringAsync(path, TestContext.Current.CancellationToken);
            var title = Assert.Single(Title().Matches(page)).Groups[1].Value;

            Assert.Single(PageIcon().Matches(page));
            Assert.NotEmpty(title.Trim());
            Assert.DoesNotContain("<", title);
        }

        /// <summary>
        /// Matches the content of the title a dialog takes onto its header bar.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<div class=\"wx-modal-header fs-5\">(.*?)</div>", RegexOptions.Singleline)]
        private static partial Regex Title();

        /// <summary>
        /// Matches the meta tag a page names its icon in.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<meta name=\"kleenestar\\.page\\.icon(?:\\.image)?\" content=\"[^\"]+\"")]
        private static partial Regex PageIcon();
    }
}
