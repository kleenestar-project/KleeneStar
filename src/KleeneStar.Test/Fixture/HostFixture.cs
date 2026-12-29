using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

// one host serves the test classes, which run beside each other
[assembly: AssemblyFixture(typeof(KleeneStar.Test.Fixture.HostFixture))]

namespace KleeneStar.Test.Fixture
{
    /// <summary>
    /// Runs the built host with every plugin as a process of its own, on free ports and in an
    /// empty working directory, so that a test sees exactly what a browser would be answered.
    /// </summary>
    public sealed class HostFixture : IAsyncLifetime
    {
        private const string Password = "host-test-password";
        private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(3);

        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"kleenestar-host-{Guid.NewGuid():N}");
        private readonly ConcurrentQueue<string> _log = new();
        private readonly TaskCompletionSource _seeded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Process _process;

        /// <summary>
        /// Gets a client without an account that talks plain http.
        /// </summary>
        public HttpClient Anonymous { get; private set; }

        /// <summary>
        /// Gets a client signed in as the administrator that talks plain http and has confirmed the
        /// password the settings pages ask for again.
        /// </summary>
        public HttpClient Administrator { get; private set; }

        /// <summary>
        /// Gets a client without an account that talks https.
        /// </summary>
        public HttpClient Https { get; private set; }

        /// <summary>
        /// Starts the host and waits until the database is seeded and the administrator is signed in.
        /// </summary>
        /// <returns>A task that completes when the host can be tested.</returns>
        public async ValueTask InitializeAsync()
        {
            try
            {
                await StartAsync();
            }
            catch
            {
                await DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// Stops the host and removes its working directory.
        /// </summary>
        /// <returns>A task that completes when nothing of the host is left.</returns>
        public async ValueTask DisposeAsync()
        {
            Anonymous?.Dispose();
            Administrator?.Dispose();
            Https?.Dispose();

            if (_process is not null)
            {
                if (!_process.HasExited)
                {
                    // nothing of the database is kept, so there is nothing to shut down in order
                    _process.Kill(entireProcessTree: true);
                    await _process.WaitForExitAsync();
                }

                _process.Dispose();
                _process = null;
            }

            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        /// <summary>
        /// Prepares the working directory, starts the process and signs the administrator in.
        /// </summary>
        /// <returns>A task that completes when the host can be tested.</returns>
        private async Task StartAsync()
        {
            var assembly = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "host.path"))).Trim();
            var http = new Uri($"http://localhost:{FreePort()}/");
            var https = new Uri($"https://localhost:{FreePort()}/");

            Directory.CreateDirectory(Path.Combine(_directory, "data", "db"));
            Directory.CreateDirectory(Path.Combine(_directory, "settings"));

            foreach (var file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(assembly), "settings"), "*.json"))
            {
                File.Copy(file, Path.Combine(_directory, "settings", Path.GetFileName(file)));
            }

            var thumbprint = WriteCertificate(Path.Combine(_directory, "host.pfx"));
            var start = new ProcessStartInfo("dotnet", [assembly])
            {
                WorkingDirectory = _directory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            start.Environment["WEBEXPRESS_WebExpress__Endpoints__0__Uri"] = http.ToString();
            start.Environment["WEBEXPRESS_WebExpress__Endpoints__1__Uri"] = https.ToString();
            start.Environment["WEBEXPRESS_WebExpress__Endpoints__1__PfxFile"] = Path.Combine(_directory, "host.pfx");
            start.Environment["WEBEXPRESS_WebExpress__Endpoints__1__Password"] = Password;
            start.Environment["WEBEXPRESS_WebExpress__ExternalUri"] = http.ToString();
            // a Release build would invent a password and demand another one at the first sign-in
            start.Environment["WEBEXPRESS_Plugins__kleenestar.core__Administrator__InitialPassword"] = Password;
            start.Environment["WEBEXPRESS_Plugins__kleenestar.core__Administrator__RequirePasswordChange"] = "false";

            _process = Process.Start(start);
            _process.OutputDataReceived += (_, e) => Observe(e.Data);
            _process.ErrorDataReceived += (_, e) => Observe(e.Data);
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();

            Anonymous = CreateClient(http);
            Administrator = CreateClient(http);
            Https = CreateClient(https, thumbprint);

            var finished = await Task.WhenAny(_seeded.Task, _process.WaitForExitAsync(), Task.Delay(_startTimeout));

            if (finished != _seeded.Task)
            {
                throw new InvalidOperationException($"The host did not start:{Environment.NewLine}{string.Join(Environment.NewLine, _log)}");
            }

            using var signIn = await Administrator.PostAsJsonAsync("/kleenestar/api/1/session", new { username = "admin", password = Password });
            signIn.EnsureSuccessStatusCode();

            await ConfirmSettingsAsync();
        }

        /// <summary>
        /// Confirms the administrator's password as the prompt in front of the settings pages does;
        /// without it every one of them answers the prompt instead of itself.
        /// </summary>
        /// <returns>A task that completes when the settings pages open.</returns>
        private async Task ConfirmSettingsAsync()
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, "/kleenestar/settings/tenants");
            ask.Headers.Add("Accept", "application/json");
            ask.Headers.Add("X-WebExpress-Elevation", "1");

            using var asked = await Administrator.SendAsync(ask);
            using var challenge = await asked.Content.ReadFromJsonAsync<JsonDocument>();
            var elevation = challenge.RootElement.GetProperty("elevation");
            var application = Uri.EscapeDataString(elevation.GetProperty("application").GetString());

            using var confirm = new HttpRequestMessage(HttpMethod.Post, $"/api/auth/elevate?application={application}")
            {
                Content = JsonContent.Create(new
                {
                    challenge = elevation.GetProperty("challenge").GetString(),
                    method = "password",
                    proof = new { password = Password }
                })
            };
            confirm.Headers.Add("X-WebExpress-Auth", "1");

            using var confirmed = await Administrator.SendAsync(confirm);
            confirmed.EnsureSuccessStatusCode();
        }

        /// <summary>
        /// Keeps the end of the log for a failed start and notices when the seeding is over. The
        /// host answers requests, and reports itself healthy, while its plugins still write their
        /// demonstration data; the path index is built once they are done.
        /// </summary>
        /// <param name="line">The line the host wrote, or null at the end of the stream.</param>
        private void Observe(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            _log.Enqueue(line.Trim());

            while (_log.Count > 40)
            {
                _log.TryDequeue(out _);
            }

            if (line.Contains("Object paths:", StringComparison.Ordinal))
            {
                _seeded.TrySetResult();
            }
        }

        /// <summary>
        /// Creates a client that shows every answer as it was sent, redirects included.
        /// </summary>
        /// <param name="address">The address of the host.</param>
        /// <param name="thumbprint">The only certificate accepted over https, or null.</param>
        /// <returns>The client.</returns>
        private static HttpClient CreateClient(Uri address, string thumbprint = null)
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                CookieContainer = new CookieContainer()
            };

            if (thumbprint is not null)
            {
                handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate?.Thumbprint == thumbprint;
            }

            return new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(60) };
        }

        /// <summary>
        /// Writes a self-signed certificate for the https endpoint.
        /// </summary>
        /// <param name="path">The file to write.</param>
        /// <returns>The thumbprint of the certificate.</returns>
        private static string WriteCertificate(string path)
        {
            using var key = RSA.Create(2048);
            var names = new SubjectAlternativeNameBuilder();
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());

            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

            File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, Password));

            return certificate.Thumbprint;
        }

        /// <summary>
        /// Asks the system for a port nobody listens on.
        /// </summary>
        /// <returns>The port.</returns>
        private static int FreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);

            listener.Start();

            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
