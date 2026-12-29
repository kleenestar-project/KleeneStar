using KleeneStar.Test.Fixture;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KleeneStar.Test
{
    /// <summary>
    /// Proves on the running host that a file dropped on the upload control is attached to the
    /// object, whatever its kind. The file is sent as the control sends it: to the address the page
    /// names, because a page that does not store it answers a success all the same. The objects are
    /// those of the demonstration data.
    /// </summary>
    /// <param name="host">The running host.</param>
    public sealed partial class UnitTestAttachmentUpload(HostFixture host)
    {
        /// <summary>
        /// Tests every page that offers the upload.
        /// </summary>
        /// <param name="page">The page the control stands on.</param>
        /// <param name="key">The key of the object.</param>
        [Theory]
        [InlineData("/kleenestar/issue/ACME-2000/attachments", "ACME-2000")]
        [InlineData("/kleenestar/issue/ACME-1000/attachments", "ACME-1000")]
        [InlineData("/kleenestar/issue/ACME-3000", "ACME-3000")]
        [InlineData("/kleenestar/issue/ACME-3000/preview", "ACME-3000")]
        [InlineData("/kleenestar/asset/CMDB-5000", "CMDB-5000")]
        public async Task UploadIsStored(string page, string key)
        {
            // arrange
            var name = $"{Guid.NewGuid():N}.txt";
            var control = await ReadControlAsync(page);

            // act
            using var response = await UploadAsync(control, name, "content of the file");

            // validation
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(name, await ReadNamesAsync(key));
        }

        /// <summary>
        /// Tests that files sent at the same moment are all attached.
        /// </summary>
        [Fact]
        public async Task UploadsAtOnceAreStored()
        {
            // arrange
            var names = Enumerable.Range(0, 6).Select(_ => $"{Guid.NewGuid():N}.txt").ToList();
            var control = await ReadControlAsync("/kleenestar/issue/ACME-3001");

            // act
            var responses = await Task.WhenAll(names.Select(x => UploadAsync(control, x, x)));

            // validation
            Assert.All(responses, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
            Assert.Empty(names.Except(await ReadNamesAsync("ACME-3001")));
        }

        /// <summary>
        /// Reads the upload control of a page.
        /// </summary>
        /// <param name="page">The address of the page.</param>
        /// <returns>The address the control sends to and the field that names the control.</returns>
        private async Task<(string Uri, string Name)> ReadControlAsync(string page)
        {
            var html = await host.Administrator.GetStringAsync(page, TestContext.Current.CancellationToken);
            var control = UploadControl().Match(html);

            Assert.True(control.Success, $"{page} offers no upload.");

            return (Attribute(control.Value, "data-uri"), Attribute(control.Value, "name"));
        }

        /// <summary>
        /// Sends a file as the upload control does.
        /// </summary>
        /// <param name="control">The control.</param>
        /// <param name="name">The name of the file.</param>
        /// <param name="content">The content of the file.</param>
        /// <returns>The answer.</returns>
        private async Task<HttpResponseMessage> UploadAsync((string Uri, string Name) control, string name, string content)
        {
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

            // a browser quotes the names, which the client does not do by itself
            using var form = new MultipartFormDataContent
            {
                { file, "\"file\"", $"\"{name}\"" },
                { new StringContent("object-attachment-upload"), $"\"{control.Name}\"" }
            };

            return await host.Administrator.PostAsync(control.Uri, form, TestContext.Current.CancellationToken);
        }

        /// <summary>
        /// Reads the names of the files attached to an object.
        /// </summary>
        /// <param name="key">The key of the object.</param>
        /// <returns>The names.</returns>
        private async Task<List<string>> ReadNamesAsync(string key)
        {
            var json = await host.Administrator.GetStringAsync($"/kleenestar/api/1/attachments/{key}", TestContext.Current.CancellationToken);
            using var document = JsonDocument.Parse(json);

            return [.. document.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("name").GetString())];
        }

        /// <summary>
        /// Reads an attribute of an element.
        /// </summary>
        /// <param name="element">The opening tag.</param>
        /// <param name="name">The name of the attribute.</param>
        /// <returns>The value.</returns>
        private static string Attribute(string element, string name)
        {
            var match = Regex.Match(element, $"\\s{name}=\"([^\"]*)\"");

            Assert.True(match.Success, $"The upload control has no {name}: {element}");

            return WebUtility.HtmlDecode(match.Groups[1].Value);
        }

        /// <summary>
        /// Finds the opening tag of the upload control.
        /// </summary>
        /// <returns>The expression.</returns>
        [GeneratedRegex("<div[^>]*\\sid=\"object-attachment-upload\"[^>]*>")]
        private static partial Regex UploadControl();
    }
}
