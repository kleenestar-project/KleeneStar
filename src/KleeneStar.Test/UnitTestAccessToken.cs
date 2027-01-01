using KleeneStar.Test.Fixture;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host how a personal access token lives: created without a date it
    /// never expires, nothing about it can be changed, and it ends when its owner revokes it.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestAccessToken(HostFixture host)
    {
        private const string Tokens = "/kleenestar/api/1/profile/tokens";
        private const string Page = "/kleenestar/profile/tokens";

        /// <summary>
        /// Tests a token from its creation to its removal.
        /// </summary>
        [Fact]
        public async Task TokenWithoutADateEndsByItsOwnerOnly()
        {
            // arrange
            var name = "Token " + Guid.NewGuid().ToString("N");

            // act
            var (created, answer) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Post, Tokens, new { name, scopes = "" });
            var secret = answer?.GetProperty("message").GetString();

            // validation: the signed token carries an end nobody reaches, the stored one has none
            Assert.Equal(HttpStatusCode.OK, created);
            Assert.True(Expiry(secret) > DateTimeOffset.UtcNow.AddYears(99));
            Assert.Equal(HttpStatusCode.OK, await UseAsync(secret));

            var row = await RowAsync(name);
            Assert.DoesNotContain("tokens/edit", row);

            // the menu of the row revokes it, and nothing else about it changes
            var revoke = Option().Match(row);
            Assert.Contains("/tokens/revoke?id=", revoke.Groups[1].Value);
            var id = revoke.Groups[1].Value.Split("id=")[1];

            var (_, stored) = await HostFixture.AskAsync(host.Administrator, HttpMethod.Get, $"{Tokens}?id={id}");
            Assert.Equal(name, stored?.GetProperty("data").GetProperty("Name").GetString());
            Assert.Equal(JsonValueKind.Null, stored?.GetProperty("data").GetProperty("Expires").ValueKind);

            foreach (var method in new[] { HttpMethod.Put, HttpMethod.Patch })
            {
                var (changed, _) = await HostFixture.AskAsync(host.Administrator, method, $"{Tokens}?id={id}", new { name = "Other", scopes = "" });
                Assert.Equal(HttpStatusCode.Forbidden, changed);
            }

            using (await host.Administrator.GetAsync($"{Page}/revoke?id={id}", TestContext.Current.CancellationToken)) { }

            Assert.Equal(HttpStatusCode.Unauthorized, await UseAsync(secret));
            Assert.Contains("/tokens/delete?id=", Option().Match(await RowAsync(name)).Groups[1].Value);

            using (await host.Administrator.GetAsync($"{Page}/delete?id={id}", TestContext.Current.CancellationToken)) { }

            Assert.Equal(HttpStatusCode.Unauthorized, await UseAsync(secret));
            Assert.Null(await RowAsync(name));
        }

        /// <summary>
        /// Reads the end a signed token carries.
        /// </summary>
        /// <param name="secret">The token.</param>
        /// <returns>The end.</returns>
        private static DateTimeOffset Expiry(string secret)
        {
            var payload = secret.Split('.')[1].Replace('-', '+').Replace('_', '/');
            var claims = JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '=')));

            return DateTimeOffset.FromUnixTimeSeconds(claims.GetProperty("exp").GetInt64());
        }

        /// <summary>
        /// Reads the tokens of the account with a token as the only credential.
        /// </summary>
        /// <param name="secret">The token.</param>
        /// <returns>The status.</returns>
        private async Task<HttpStatusCode> UseAsync(string secret)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Tokens);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var response = await host.Anonymous.SendAsync(request, TestContext.Current.CancellationToken);

            return response.StatusCode;
        }

        /// <summary>
        /// Reads the row of a token from the page of the profile.
        /// </summary>
        /// <param name="name">The name of the token.</param>
        /// <returns>The markup of the row, or null when the page lists no such token.</returns>
        private async Task<string> RowAsync(string name)
        {
            var html = await host.Administrator.GetStringAsync(Page, TestContext.Current.CancellationToken);

            return html.Split("wx-table-row").Skip(1).FirstOrDefault(x => x.Contains(name));
        }

        /// <summary>
        /// Finds the address of an entry in the menu of a row.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("wx-table-options.*?data-uri=\"([^\"]+)\"", RegexOptions.Singleline)]
        private static partial Regex Option();
    }
}
