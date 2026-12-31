using KleeneStar.Test.Fixture;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host where the page of an object goes on once the object is deleted.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestObjectDelete(HostFixture host)
    {
        private const string Objects = "/kleenestar/api/1/objects";

        /// <summary>
        /// Tests that the answer of the delete names the home page of the workspace, and that the
        /// page opens.
        /// </summary>
        [Fact]
        public async Task DeleteNamesTheHomePageOfTheWorkspace()
        {
            // arrange: a copy of a demonstration object, so the others keep theirs
            var page = await host.Administrator.GetStringAsync("/kleenestar/issue/ACME-3000", TestContext.Current.CancellationToken);
            var source = ObjectId().Match(page).Groups[1].Value;
            var (copied, copy) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, $"{Objects}?id={source}", new { summary = "To be deleted" });
            Assert.Equal(HttpStatusCode.OK, copied);
            var data = copy.Value.GetProperty("data");
            var id = data.GetProperty("id").GetString();
            var address = new Uri(data.GetProperty("uri").GetString()).PathAndQuery;

            // act
            var (deleted, answer) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Delete, $"{Objects}?id={id}");

            // validation
            Assert.Equal(HttpStatusCode.OK, deleted);
            Assert.False(answer.Value.TryGetProperty("message", out _));
            var home = new Uri(answer.Value.GetProperty("uri").GetString());
            Assert.EndsWith("/documents/ACME", home.AbsolutePath);

            using var opened = await host.Administrator.GetAsync(home.PathAndQuery, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);

            using var gone = await host.Administrator.GetAsync(address, TestContext.Current.CancellationToken);
            Assert.NotEqual(id, ObjectId().Match(await gone.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Groups[1].Value);
        }

        /// <summary>
        /// Finds the object a page shows, which the script that follows the delete reads.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<meta name=\"kleenestar\\.object\" content=\"([^\"]+)\"")]
        private static partial Regex ObjectId();
    }
}
