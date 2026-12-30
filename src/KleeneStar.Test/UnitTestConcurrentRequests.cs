using KleeneStar.Test.Fixture;
using System.Net;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host that pages asked for by several requests at once answer each of
    /// them as they answer a single one. Most fragments exist once and serve every request, so one
    /// that keeps something of a request while it renders shows it to the others.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestConcurrentRequests(HostFixture host)
    {
        private const int Readers = 24;

        /// <summary>
        /// Tests the wizards, whose cards are read for every request.
        /// </summary>
        /// <param name="page">The address of the wizard.</param>
        [Theory]
        [InlineData("/kleenestar/objects/add")]
        [InlineData("/kleenestar/workspaces/add")]
        public async Task WizardOffersTheSameCards(string page)
        {
            // arrange
            var expected = Cards(await host.Administrator.GetStringAsync(page, TestContext.Current.CancellationToken));

            // act
            var answers = await Task.WhenAll(Enumerable.Range(0, Readers).Select(_ => ReadAsync(page)));

            // validation
            Assert.NotEmpty(expected);
            Assert.All(answers, x => Assert.Equal(HttpStatusCode.OK, x.Status));
            Assert.All(answers, x => Assert.Equal(expected, Cards(x.Html)));
        }

        /// <summary>
        /// Tests the page that offers several depths and marks the one it shows.
        /// </summary>
        [Fact]
        public async Task ImpactMarksTheDepthAskedFor()
        {
            // arrange
            const string page = "/kleenestar/issue/ACME-3000/impact";
            var addresses = Depth().Matches(await host.Administrator.GetStringAsync(page, TestContext.Current.CancellationToken))
                .Select(x => WebUtility.HtmlDecode(x.Groups[1].Value))
                .Distinct()
                .ToList();
            var expected = new Dictionary<string, string>();

            foreach (var address in addresses)
            {
                expected[address] = Depths((await ReadAsync(address)).Html);
            }

            // act
            var answers = await Task.WhenAll(Enumerable.Range(0, Readers).Select(async x =>
            {
                var address = addresses[x % addresses.Count];

                return (Address: address, Answer: await ReadAsync(address));
            }));

            // validation
            Assert.True(expected.Values.Distinct().Count() > 1, "The page does not mark the depth.");
            Assert.All(answers, x => Assert.Equal(HttpStatusCode.OK, x.Answer.Status));
            Assert.All(answers, x => Assert.Equal(expected[x.Address], Depths(x.Answer.Html)));
        }

        /// <summary>
        /// Tests that objects created at once in one workspace are all stored, each under a key of
        /// its own.
        /// </summary>
        [Fact]
        public async Task ObjectsCreatedAtOnceAreAllStored()
        {
            // arrange
            const string corporateDecision = "1734C182-8ADE-430D-81A4-D1DB8B9C2B64";

            // act
            var answers = await Task.WhenAll(Enumerable.Range(0, Readers).Select(x => HostFixture.AskAsync
            (
                host.Administrator,
                HttpMethod.Post,
                "/kleenestar/api/1/objects",
                new { ClassId = corporateDecision, Summary = $"Created at once {x}" }
            )));

            // validation
            Assert.All(answers, x => Assert.Equal(HttpStatusCode.OK, x.Status));

            var keys = answers.Select(x => x.Answer.Value.GetProperty("data").GetProperty("key").GetString()).ToList();
            Assert.Equal(Readers, keys.Distinct().Count());
            Assert.All(keys, x => Assert.StartsWith("ACME-", x));
        }

        /// <summary>
        /// Reads a page.
        /// </summary>
        /// <param name="address">The address.</param>
        /// <returns>The status and the markup of the answer.</returns>
        private async Task<(HttpStatusCode Status, string Html)> ReadAsync(string address)
        {
            using var response = await host.Administrator.GetAsync(address, TestContext.Current.CancellationToken);

            return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        /// <summary>
        /// Returns the ids of the cards of a wizard in their order.
        /// </summary>
        /// <param name="html">The markup of the page.</param>
        /// <returns>The ids.</returns>
        private static List<string> Cards(string html)
        {
            return [.. Card().Matches(html).Select(x => x.Groups[1].Value)];
        }

        /// <summary>
        /// Returns the entries of the depth chooser in their order, as they are marked.
        /// </summary>
        /// <param name="html">The markup of the page.</param>
        /// <returns>The opening tags.</returns>
        private static string Depths(string html)
        {
            return string.Join(Environment.NewLine, Depth().Matches(html).Select(x => x.Value));
        }

        /// <summary>
        /// Finds the opening tag of a card.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<div(?=[^>]*class=\"wx-tile-card\")[^>]*\\sid=\"([^\"]+)\"")]
        private static partial Regex Card();

        /// <summary>
        /// Finds the opening tag of an entry of the depth chooser.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<a(?=[^>]*\\sid=\"impact-depth-\\d+\")[^>]*\\shref=\"([^\"]+)\"[^>]*>")]
        private static partial Regex Depth();
    }
}
