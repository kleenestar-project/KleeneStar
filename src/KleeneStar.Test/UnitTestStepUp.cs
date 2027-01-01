using KleeneStar.Test.Fixture;
using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on a running host what the administration asks for before it opens: the password of
    /// the account, or a code of the authenticator app once the account has a second factor.
    /// </summary>
    public sealed class UnitTestStepUp
    {
        private const string SettingsPage = "/kleenestar/settings/tenants";
        private const string SecondFactor = "/kleenestar/api/1/profile/secondfactor";

        /// <summary>
        /// Tests that a second factor takes the place of the password: the settings ask for a code,
        /// the password is refused, and the code opens them.
        /// </summary>
        [Fact]
        public async Task SettingsAskForTheCodeInsteadOfThePassword()
        {
            // a host of its own, since the second factor belongs to the administrator all other tests use
            await using var host = new HostFixture();
            await host.InitializeAsync();

            var client = host.Anonymous;
            await HostFixture.SignInAsync(client);

            // without a second factor the password is asked for
            var (status, question) = await HostFixture.AskAsync(client, HttpMethod.Get, SettingsPage);
            Assert.Equal(HttpStatusCode.Forbidden, status);
            Assert.Equal("password", Method(question));

            var secret = await SetUpSecondFactorAsync(client);

            // with it the code is
            (status, question) = await HostFixture.AskAsync(client, HttpMethod.Get, SettingsPage);
            Assert.Equal(HttpStatusCode.Forbidden, status);
            Assert.Equal("totp", Method(question));

            // the password opens nothing any more, neither as itself nor as a code
            Assert.Equal(HttpStatusCode.Forbidden, await HostFixture.ElevateAsync(client, question.Value, "password", new { password = HostFixture.Password }));
            Assert.Equal(HttpStatusCode.Forbidden, await HostFixture.ElevateAsync(client, question.Value, "totp", new { code = HostFixture.Password }));
            (status, question) = await HostFixture.AskAsync(client, HttpMethod.Get, SettingsPage);
            Assert.Equal(HttpStatusCode.Forbidden, status);

            Assert.Equal(HttpStatusCode.OK, await HostFixture.ElevateAsync(client, question.Value, "totp", new { code = await CodeAsync(secret, 0) }));

            using var page = await client.GetAsync(SettingsPage, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        }

        /// <summary>
        /// Gives the signed-in account a second factor, which is confirmed with the password.
        /// </summary>
        /// <param name="client">The signed-in client.</param>
        /// <returns>The secret the codes are made of.</returns>
        private static async Task<byte[]> SetUpSecondFactorAsync(HttpClient client)
        {
            var (_, question) = await HostFixture.AskAsync(client, HttpMethod.Post, SecondFactor, new { });
            Assert.Equal("password", Method(question));
            Assert.Equal(HttpStatusCode.OK, await HostFixture.ElevateAsync(client, question.Value, "password", new { password = HostFixture.Password }));

            var (status, setup) = await HostFixture.AskAsync(client, HttpMethod.Post, SecondFactor, new { });
            Assert.Equal(HttpStatusCode.OK, status);

            var secret = FromBase32(Property(setup.Value, "secret"));

            // the code of the step before, since a code counts once and the next one opens the settings
            (status, _) = await HostFixture.AskAsync(client, HttpMethod.Put, SecondFactor, new { setup = Property(setup.Value, "setup"), code = await CodeAsync(secret, -1) });
            Assert.Equal(HttpStatusCode.OK, status);

            return secret;
        }

        /// <summary>
        /// Returns the method a question for a confirmation offers.
        /// </summary>
        /// <param name="question">The answer that carried the question.</param>
        /// <returns>The id of the method.</returns>
        private static string Method(JsonElement? question)
        {
            return question.Value.GetProperty("elevation").GetProperty("method").GetProperty("method").GetString();
        }

        /// <summary>
        /// Returns a property of an answer, whatever the case of its name.
        /// </summary>
        /// <param name="answer">The answer.</param>
        /// <param name="name">The name of the property.</param>
        /// <returns>The value.</returns>
        private static string Property(JsonElement answer, string name)
        {
            return answer.EnumerateObject().Single(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)).Value.GetString();
        }

        /// <summary>
        /// Returns the code an authenticator app shows (RFC 6238: 30 seconds, six digits, SHA-1).
        /// </summary>
        /// <param name="secret">The secret.</param>
        /// <param name="offset">The number of steps before (negative) or after the current one.</param>
        /// <returns>The code, with some seconds left before the current step ends.</returns>
        private static async Task<string> CodeAsync(byte[] secret, int offset)
        {
            var remaining = 30 - DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 30;

            if (remaining < 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(remaining), TestContext.Current.CancellationToken);
            }

            var counter = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 + offset);

            var hash = HMACSHA1.HashData(secret, counter);
            var value = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(hash[^1] & 0x0F)) & 0x7FFFFFFF;

            return (value % 1_000_000).ToString("D6");
        }

        /// <summary>
        /// Decodes the secret as authenticator apps are given it.
        /// </summary>
        /// <param name="text">The secret in Base32.</param>
        /// <returns>The bytes.</returns>
        private static byte[] FromBase32(string text)
        {
            var bytes = new List<byte>();
            var (buffer, bits) = (0, 0);

            foreach (var character in text.TrimEnd('='))
            {
                buffer = (buffer << 5 | "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(character)) & 0xFFF;
                bits += 5;

                if (bits >= 8)
                {
                    bits -= 8;
                    bytes.Add((byte)(buffer >> bits));
                }
            }

            return [.. bytes];
        }
    }
}
