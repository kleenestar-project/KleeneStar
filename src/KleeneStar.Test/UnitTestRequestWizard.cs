using KleeneStar.Test.Fixture;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host how a new request of the portal starts: with the question what
    /// the problem is and the knowledge articles that may solve it, and only then with the form,
    /// which takes the problem over as title and description.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestRequestWizard(HostFixture host)
    {
        private const string Endpoint = "/portal/api/1/requestwizard?part=";

        /// <summary>
        /// Tests that the first step asks for the problem, has to be answered and holds the frame of
        /// the articles, in the wizard as well as behind a card.
        /// </summary>
        /// <param name="path">The address.</param>
        /// <param name="steps">The steps.</param>
        [Theory]
        [InlineData("/portal/newrequest", "problem portal choice details visibility")]
        [InlineData("/portal/types/sd-incident/new/software-issue", "problem details visibility")]
        [InlineData("/portal/types/sd-incident/new", "problem details visibility")]
        public async Task StartsWithTheProblem(string path, string steps)
        {
            var page = await host.Administrator.GetStringAsync(path, TestContext.Current.CancellationToken);
            var field = Assert.Single(Problem().Matches(page)).Value;

            Assert.Equal(steps.Split(' '), Step().Matches(page).Select(x => x.Groups[1].Value));
            Assert.Contains(" required=", field);
            Assert.Contains(" maxlength=", field);
            Assert.Contains("/portal/api/1/knowledge/solutions\"", page);
            Assert.Contains("/portal/api/1/knowledge/article\"", page);
        }

        /// <summary>
        /// Tests that the request is created from everything the wizard collected, and that its own
        /// fields do not reach the request.
        /// </summary>
        [Fact]
        public async Task TheAnswersOfTheWizardCreateTheRequest()
        {
            var (status, answer) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, "/portal/api/1/issues", new
            {
                choice = "sd-incident:",
                title = "The client crashes on the second floor",
                audience = "participants",
                wizardProblem = "A marker of the wizard",
                wizardContext = "sd-incident:",
                wizardDetailsContext = "A marker of the wizard"
            });

            Assert.True((int)status is 200 or 201, $"{status}: {answer}");

            var address = new Uri(new Uri(host.Administrator.BaseAddress, "/"), Address().Match(answer.ToString()).Value);
            var page = await host.Administrator.GetStringAsync(address, TestContext.Current.CancellationToken);

            Assert.Contains("The client crashes on the second floor", page);
            Assert.DoesNotContain("A marker of the wizard", page);
        }

        /// <summary>
        /// Tests that a problem finds its articles page by page, and that a page beyond the last one
        /// is the last one.
        /// </summary>
        [Fact]
        public async Task AProblemFindsItsArticles()
        {
            var first = await FindAsync(new { problem = "Hand over" });
            var last = await FindAsync(new { problem = "Hand over", page = 99 });
            var pages = first.GetProperty("pages").GetInt32();

            Assert.InRange(first.GetProperty("items").GetArrayLength(), 1, 5);
            Assert.Equal(pages - 1, last.GetProperty("page").GetInt32());
            Assert.NotEmpty(last.GetProperty("items").EnumerateArray());
            Assert.Contains(first.GetProperty("items").EnumerateArray(), x => x.GetProperty("uri").GetString().EndsWith("/knowledge/SD-45004", StringComparison.Ordinal));
        }

        /// <summary>
        /// Tests that a problem without an article finds none, which opens the way to the request.
        /// </summary>
        /// <param name="problem">The problem.</param>
        [Theory]
        [InlineData("Kaffeemaschine entkalken")]
        [InlineData("")]
        public async Task WithoutAnArticleNothingIsFound(string problem)
        {
            Assert.Empty((await FindAsync(new { problem })).GetProperty("items").EnumerateArray());
        }

        /// <summary>
        /// Tests that the text of an article can be read from the dialog, and that one the portal
        /// does not have is not found there.
        /// </summary>
        [Fact]
        public async Task AnArticleIsReadInTheDialog()
        {
            const string endpoint = "/portal/api/1/knowledge/article?portal=it-services&article=";
            var (status, article) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "SD-45004");
            var (missing, _) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "SD-1");
            var (refused, _) = await HostFixture.AskAsync(host.Anonymous, HttpMethod.Get, endpoint + "SD-45004");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.NotEmpty(article.Value.GetProperty("title").GetString());
            Assert.Contains("SD-45004", article.Value.GetProperty("updated").GetString());
            Assert.Contains("\"doc\"", article.Value.GetProperty("content").GetString());
            Assert.Equal(HttpStatusCode.NotFound, missing);
            Assert.Equal(HttpStatusCode.Unauthorized, refused);
        }

        /// <summary>
        /// Tests that the requests and the articles of a portal are tabs of one head, and that a
        /// portal without a knowledge base has none.
        /// </summary>
        [Fact]
        public async Task TheKnowledgeBaseIsATabOfThePortal()
        {
            var requests = await host.Administrator.GetStringAsync("/portal/services/it-services", TestContext.Current.CancellationToken);
            var articles = await host.Administrator.GetStringAsync("/portal/services/it-services/knowledge", TestContext.Current.CancellationToken);
            var without = await host.Administrator.GetStringAsync("/portal/services/acme-workplace", TestContext.Current.CancellationToken);

            Assert.Equal("requests", Assert.Single(ActiveTab().Matches(requests)).Groups[1].Value);
            Assert.Equal("knowledge", Assert.Single(ActiveTab().Matches(articles)).Groups[1].Value);
            Assert.DoesNotContain("portal-tab-", without);

            // the dialog of a new request opens on every page of the portal, so each brings its script
            Assert.Contains("includeknowledge.bundle.", without);
        }

        /// <summary>
        /// Tests that the articles of a portal are a feed that grows by a page at a time, narrowed
        /// by a search, and that a portal the reader does not see has none.
        /// </summary>
        [Fact]
        public async Task TheKnowledgeBaseIsAFeed()
        {
            const string endpoint = "/portal/api/1/knowledge?portal=";
            var page = await host.Administrator.GetStringAsync("/portal/services/it-services/knowledge", TestContext.Current.CancellationToken);
            var (_, first) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "it-services&p=0&l=5");
            var (_, second) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "it-services&p=1&l=5");
            var (_, found) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "it-services&q=pending%20reset");
            var (_, missing) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, endpoint + "no-such-portal");
            var entry = first.Value.GetProperty("items")[0];

            // the feed waits in a template, from which every search starts a new one
            Assert.Matches("<template>\\s*<div[^>]* class=\"wx-webapp-feed[^>]*>\\s*<wx-service[^>]* base-uri=\"[^\"]*/portal/api/1/knowledge\\?portal=it-services\"", page);
            Assert.Equal(5, first.Value.GetProperty("items").GetArrayLength());
            Assert.Equal(first.Value.GetProperty("pagination").GetProperty("total").GetInt32(), 5 + second.Value.GetProperty("items").GetArrayLength());
            Assert.Empty(Keys(first).Intersect(Keys(second)));
            Assert.Contains(entry.GetProperty("id").GetString(), entry.GetProperty("meta").GetString());
            Assert.EndsWith("/knowledge/" + entry.GetProperty("id").GetString(), entry.GetProperty("uri").GetString());
            Assert.Equal("SD-45004", Keys(found).First());
            Assert.Empty(Keys(missing));

            static IEnumerable<string> Keys(JsonElement? answer) => answer.Value.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetString());
        }

        /// <summary>
        /// Tests the order of the page of an article: the way back before the title, the share
        /// behind it, the like below the text.
        /// </summary>
        [Fact]
        public async Task AnArticleIsSharedAboveAndLikedBelow()
        {
            var page = await host.Administrator.GetStringAsync("/portal/services/it-services/knowledge/SD-45004", TestContext.Current.CancellationToken);
            string[] parts = ["id=\"portal-article-overview\"", "<h2", "id=\"portal-article-share\"", "id=\"portal-article-content\"", "id=\"portal-article-like\""];
            var places = parts.Select(x => page.IndexOf(x, StringComparison.Ordinal)).ToList();

            Assert.DoesNotContain(-1, places);
            Assert.Equal(places.Order(), places);
            Assert.Contains("/portal/services/it-services/knowledge/SD-45004/share", page);
            Assert.Contains("/portal/api/1/knowledge/like\"", page);
        }

        /// <summary>
        /// Tests that a like is counted, shown in the feed and taken back, and that it belongs to
        /// somebody.
        /// </summary>
        [Fact]
        public async Task AnArticleIsLiked()
        {
            const string endpoint = "/portal/api/1/knowledge/like";
            var article = new { portal = "it-services", article = "SD-45003" };
            var (_, liked) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint, article);
            var (_, feed) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, "/portal/api/1/knowledge?portal=it-services&l=50");
            var (_, undone) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint, article);
            var (missing, _) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint, new { portal = "it-services", article = "SD-1" });
            var (refused, _) = await HostFixture.AskAsync(host.Anonymous, HttpMethod.Post, endpoint, article);
            var metric = Assert.Single(feed.Value.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetString() == article.article).GetProperty("metrics")[0];

            Assert.True(liked.Value.GetProperty("active").GetBoolean());
            Assert.Equal(liked.Value.GetProperty("value").GetString(), metric.GetProperty("value").GetString());
            Assert.True(metric.GetProperty("active").GetBoolean());
            Assert.False(undone.Value.GetProperty("active").GetBoolean());
            Assert.Equal(HttpStatusCode.NotFound, missing);
            Assert.Equal(HttpStatusCode.Unauthorized, refused);
        }

        /// <summary>
        /// Tests that the dialog offers recipients, that a share tells them, and that one without
        /// anybody says why it is refused.
        /// </summary>
        [Fact]
        public async Task AnArticleIsShared()
        {
            const string endpoint = "/portal/api/1/knowledge/share?portal=it-services&article=";
            var dialog = await host.Administrator.GetStringAsync("/portal/services/it-services/knowledge/SD-45004/share", TestContext.Current.CancellationToken);
            var targets = Recipient().Matches(dialog).Select(x => x.Value).Distinct().ToArray();
            var (nobody, reason) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint + "SD-45004", new { identities = "" });
            var (missing, _) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint + "SD-1", new { identities = "" });

            Assert.NotEmpty(targets);

            var (shared, answer) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, endpoint + "SD-45004", new { identities = string.Join(';', targets), message = "Please read." });

            Assert.True(shared == HttpStatusCode.OK, $"{shared}: {answer}");
            Assert.Equal(HttpStatusCode.BadRequest, nobody);
            Assert.DoesNotContain("knowledge.share", reason.Value.GetProperty("message").GetString());
            Assert.Equal(HttpStatusCode.NotFound, missing);
        }

        /// <summary>
        /// Tests that a short problem becomes the title, and a long one the description as well.
        /// </summary>
        [Fact]
        public async Task TheProblemFillsTitleAndDescription()
        {
            const string rest = "It started after the update of last night and concerns everybody on the second floor.";
            var brief = await LoadAsync("details", new { choice = "sd-incident:software-issue", wizardProblem = "The client crashes" });
            var story = await LoadAsync("details", new { choice = "sd-incident:software-issue", wizardProblem = $"The client crashes\n{rest}" });

            Assert.Equal("The client crashes", TitleOf(brief));
            Assert.Equal("The client crashes", TitleOf(story));
            Assert.DoesNotContain(rest, brief);
            Assert.Contains(rest, story);
        }

        /// <summary>
        /// Tests that going back keeps what was changed by hand, while a title nobody touched
        /// follows the problem.
        /// </summary>
        [Fact]
        public async Task GoingBackKeepsWhatWasEntered()
        {
            object Answers(string title) => new
            {
                choice = "sd-incident:software-issue",
                wizardContext = "sd-incident:software-issue",
                wizardProblem = "The server crashes",
                wizardDetailsContext = "The client crashes",
                title
            };

            Assert.Equal("My own title", TitleOf(await LoadAsync("details", Answers("My own title"))));
            Assert.Equal("The server crashes", TitleOf(await LoadAsync("details", Answers("The client crashes"))));
        }

        /// <summary>
        /// Asks for the articles of a problem as the first step does.
        /// </summary>
        /// <param name="question">The problem and the page.</param>
        /// <returns>The answer.</returns>
        private async Task<JsonElement> FindAsync(object question)
        {
            var (status, answer) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, "/portal/api/1/knowledge/solutions", question);

            Assert.Equal(HttpStatusCode.OK, status);

            return answer.Value;
        }

        /// <summary>
        /// Loads a step as the wizard does.
        /// </summary>
        /// <param name="part">The step.</param>
        /// <param name="answers">The answers so far.</param>
        /// <returns>The markup, or null when the step is left out.</returns>
        private async Task<string> LoadAsync(string part, object answers)
        {
            using var response = await host.Administrator.PostAsJsonAsync(Endpoint + part, answers, TestContext.Current.CancellationToken);

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return null;
            }

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        /// <summary>
        /// Returns the title a step starts with.
        /// </summary>
        /// <param name="step">The markup of the step.</param>
        /// <returns>The title.</returns>
        private static string TitleOf(string step)
        {
            return Value().Match(Assert.Single(Title().Matches(step)).Value).Groups[1].Value;
        }

        [GeneratedRegex("p:[0-9a-f]{8}-[0-9a-f-]{27}")]
        private static partial Regex Recipient();

        [GeneratedRegex("/portal/issues/[A-Za-z]+-[0-9]+")]
        private static partial Regex Address();

        [GeneratedRegex("id=\"portal-step-([a-z]+)\"")]
        private static partial Regex Step();

        [GeneratedRegex("<textarea[^>]*name=\"wizardProblem\"[^>]*>")]
        private static partial Regex Problem();

        [GeneratedRegex("<a (?=[^>]*class=\"[^\"]*\\bactive\\b)[^>]*id=\"portal-tab-([a-z]+)\"")]
        private static partial Regex ActiveTab();

        [GeneratedRegex("<input[^>]*name=\"title\"[^>]*>")]
        private static partial Regex Title();

        [GeneratedRegex(" value=\"([^\"]*)\"")]
        private static partial Regex Value();
    }
}
