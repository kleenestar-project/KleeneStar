using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// A signed-in person at a browser: opens pages with everything they load, reads for a while,
    /// and now and then changes something.
    /// </summary>
    /// <remarks>
    /// It asks for what the browser asks for: the page, the menus of the header and the data of the
    /// controls, over six connections at most, and it keeps the WebSocket open on which the host
    /// announces changes. Like the scripts of the pages it reloads the table - or, on the page of an
    /// issue, the fields that name people - when anybody changes an object. Scripts, styles and
    /// pictures are left out: a browser has them in its cache.
    /// </remarks>
    public sealed class VirtualUser : IDisposable
    {
        private const string ObjectDomain = "kleenestar.model.entities.object";

        /// <summary>
        /// How long the scripts gather announcements before they reload (<c>COALESCE_MS</c>).
        /// </summary>
        private static readonly TimeSpan _coalesce = TimeSpan.FromMilliseconds(50);

        /// <summary>
        /// The menus every page fills when it is opened.
        /// </summary>
        private static readonly string[] _header =
        [
            "api/1/workspaces/dropdown", "api/1/documents/dropdown", "api/1/blogs/dropdown", "api/1/issues/dropdown",
            "api/1/assets/dropdown", "api/1/insights/dropdown", "api/1/savedsearches/dropdown", "api/1/objects/dropdown",
            "api/1/notifications/bell"
        ];

        private readonly HttpClient _client;
        private readonly CookieContainer _cookies = new();
        private readonly LoadScenario _scenario;
        private readonly LoadMetrics _metrics;
        private readonly Random _random;
        private readonly double _think;
        private readonly string _userName;
        private readonly Uri _root;
        private CancellationTokenSource _page;

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        /// <param name="address">The address of the host.</param>
        /// <param name="index">The number of the user.</param>
        /// <param name="scenario">The records to work with.</param>
        /// <param name="metrics">The measurements.</param>
        /// <param name="options">The options of the run.</param>
        public VirtualUser(Uri address, int index, LoadScenario scenario, LoadMetrics metrics, LoadOptions options)
        {
            _root = new Uri(address, "kleenestar/");
            _scenario = scenario;
            _metrics = metrics;
            _random = new Random(options.Seed * 1000 + index);
            _think = options.Think;
            _userName = LoadDatabase.UserName(index);
            _client = new HttpClient(new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.All,
                CookieContainer = _cookies,
                MaxConnectionsPerServer = 6,
                UseProxy = false
            })
            {
                BaseAddress = _root,
                Timeout = TimeSpan.FromSeconds(60)
            };
        }

        /// <summary>
        /// Signs in.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when the user is signed in.</returns>
        public async Task SignInAsync(CancellationToken token)
        {
            using var response = await _client.PostAsJsonAsync("api/1/session", new { username = _userName, password = LoadDatabase.Password }, token);
            response.EnsureSuccessStatusCode();
        }

        /// <summary>
        /// Works until the run ends.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when the user stopped.</returns>
        public async Task WorkAsync(CancellationToken token)
        {
            try
            {
                // nobody starts at the same moment
                await Task.Delay(TimeSpan.FromSeconds(_random.NextDouble() * _think), token);

                while (true)
                {
                    await StepAsync(token);
                    await Task.Delay(ThinkTime(), token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // the run is over
            }
            finally
            {
                Leave();
            }
        }

        /// <summary>
        /// Changes something without looking at a page first.
        /// </summary>
        /// <param name="change">What is done: <c>create</c>, <c>comment</c> or <c>edit</c>.</param>
        /// <param name="workspace">The workspace an issue is created in.</param>
        /// <param name="issue">The issue that is commented on or edited.</param>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when the change is answered.</returns>
        public Task WriteAsync(string change, string workspace, LoadScenario.Issue issue, CancellationToken token)
        {
            return MeasureAsync(change, true, () => change switch
            {
                "create" => SendAsync(HttpMethod.Post, "api/1/objects", new { classid = _scenario.Class(workspace, _random), Summary = $"Reported by {_userName}" }, false, token),
                "comment" => SendAsync(HttpMethod.Post, $"api/1/comments/{issue.Key}", new { body = $"Checked by {_userName}, step {_random.Next(1000)}." }, false, token),
                "edit" => SendAsync(HttpMethod.Patch, $"api/1/objects?id={issue.Id}", new { Summary = $"Revised by {_userName}, step {_random.Next(1000)}" }, false, token),
                _ => throw new ArgumentOutOfRangeException(nameof(change), change, null)
            });
        }

        /// <summary>
        /// Closes the connections.
        /// </summary>
        public void Dispose()
        {
            Leave();
            _client.Dispose();
        }

        /// <summary>
        /// Does the next thing: seven of eight times a page is opened to be read, once something is
        /// changed.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task StepAsync(CancellationToken token)
        {
            return _random.Next(100) switch
            {
                < 30 => TableAsync(token),
                < 60 => IssueAsync(_scenario.AnyIssue(_random), token),
                < 68 => BoardAsync(token),
                < 76 => SearchAsync(token),
                < 84 => DocumentAsync(token),
                < 88 => OpenAsync("home", "", ["api/1/landing/mine"], [], token),
                < 92 => CommentAsync(token),
                < 95 => EditAsync(token),
                < 98 => TransitionAsync(token),
                _ => CreateAsync(token)
            };
        }

        /// <summary>
        /// Opens the issue table of a workspace.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task TableAsync(CancellationToken token)
        {
            var workspace = _scenario.Workspace(_random);
            var table = $"api/1/issues/{workspace}/table?p={(_random.Next(4) == 0 ? _random.Next(1, 5) : 0)}";

            return OpenAsync("issue table", $"issues/{workspace}", [$"api/1/objects/{workspace}/tab", $"api/1/issues/{workspace}/quickfilter", table], [table], token);
        }

        /// <summary>
        /// Opens the board of a workspace.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task BoardAsync(CancellationToken token)
        {
            var workspace = _scenario.Workspace(_random);

            return OpenAsync("board", $"issues/{workspace}", [$"api/1/objects/{workspace}/tab", $"api/1/objects/{workspace}/kanbanquickfilter", $"api/1/objects/{workspace}/kanban"], [], token);
        }

        /// <summary>
        /// Searches across the workspaces.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task SearchAsync(CancellationToken token)
        {
            var results = $"api/1/objects/table?q={LoadScenario.Term(_random)}";

            return OpenAsync("search", "search", [results], [results], token);
        }

        /// <summary>
        /// Opens a document.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task DocumentAsync(CancellationToken token)
        {
            var key = _scenario.Document(_random);

            return OpenAsync("document", $"document/{key}", [$"api/1/comments/{key}", $"api/1/attachments/{key}", $"api/1/tags/{key}"], [], token);
        }

        /// <summary>
        /// Opens an issue.
        /// </summary>
        /// <param name="issue">The issue.</param>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private Task IssueAsync(LoadScenario.Issue issue, CancellationToken token)
        {
            var key = issue.Key;
            string[] people = [$"api/1/assignee/{key}", $"api/1/watchers/{key}"];

            return OpenAsync("issue", $"issue/{key}", [.. people, $"api/1/comments/{key}", $"api/1/attachments/{key}", $"api/1/relations/{key}", $"api/1/tags/{key}"], people, token);
        }

        /// <summary>
        /// Comments on an issue; the thread is loaded again.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private async Task CommentAsync(CancellationToken token)
        {
            var issue = _scenario.AnyIssue(_random);

            await IssueAsync(issue, token);
            await ReadAsync(token);
            await MeasureAsync("comment", true, async () =>
            {
                await SendAsync(HttpMethod.Post, $"api/1/comments/{issue.Key}", new { body = $"Checked by {_userName}, step {_random.Next(1000)}." }, false, token);
                await SendAsync(HttpMethod.Get, $"api/1/comments/{issue.Key}", null, false, token);
            });
        }

        /// <summary>
        /// Changes the summary of an issue; the page is loaded again.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private async Task EditAsync(CancellationToken token)
        {
            var issue = _scenario.AnyIssue(_random);

            await IssueAsync(issue, token);
            await ReadAsync(token);
            await MeasureAsync("edit", true, async () =>
            {
                await SendAsync(HttpMethod.Patch, $"api/1/objects?id={issue.Id}", new { Summary = $"Revised by {_userName}, step {_random.Next(1000)}" }, false, token);
                await SendAsync(HttpMethod.Get, $"issue/{issue.Key}", null, false, token);
            });
        }

        /// <summary>
        /// Moves an issue to its next state; the page is loaded again.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private async Task TransitionAsync(CancellationToken token)
        {
            var issue = _scenario.AnyIssue(_random);

            for (var attempt = 0; attempt < 50 && _scenario.Transition(issue, _random) is null; attempt++)
            {
                issue = _scenario.AnyIssue(_random);
            }

            await IssueAsync(issue, token);
            await ReadAsync(token);

            if (_scenario.Transition(issue, _random) is not { } next)
            {
                // somebody else moved it meanwhile
                return;
            }

            await MeasureAsync("transition", true, async () =>
            {
                await SendAsync(HttpMethod.Get, $"api/1/transitions/{issue.Key}?fieldid={issue.Field}&stateid={next.Target}", null, false, token);
                issue.Status = next.Name;
                await SendAsync(HttpMethod.Get, $"issue/{issue.Key}", null, false, token);
            });
        }

        /// <summary>
        /// Creates an issue; the wizard leads to its page.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private async Task CreateAsync(CancellationToken token)
        {
            var workspace = _scenario.Workspace(_random);

            await OpenAsync("wizard", "objects/add", [], [], token);
            await ReadAsync(token);
            await MeasureAsync("create", true, async () =>
            {
                var answer = await SendAsync(HttpMethod.Post, "api/1/objects", new { classid = _scenario.Class(workspace, _random), Summary = $"Reported by {_userName}" }, false, token);

                if (answer is not null)
                {
                    using var created = JsonDocument.Parse(answer);
                    await SendAsync(HttpMethod.Get, created.RootElement.GetProperty("uri").GetString(), null, false, token);
                }
            });
        }

        /// <summary>
        /// Opens a page: its markup, then the menus of the header and its data beside each other.
        /// </summary>
        /// <param name="name">The name of the page in the report.</param>
        /// <param name="page">The address of the page.</param>
        /// <param name="data">The addresses its controls load.</param>
        /// <param name="live">The addresses loaded again when an object changes.</param>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when everything is loaded.</returns>
        private async Task OpenAsync(string name, string page, string[] data, string[] live, CancellationToken token)
        {
            Leave();

            await MeasureAsync(name, false, async () =>
            {
                await SendAsync(HttpMethod.Get, page, null, false, token);
                await Task.WhenAll(_header.Concat(data).Select(x => SendAsync(HttpMethod.Get, x, null, false, token)));
            });

            _page = CancellationTokenSource.CreateLinkedTokenSource(token);
            _ = ListenAsync(live, _page.Token);
        }

        /// <summary>
        /// Leaves the open page, which closes its WebSocket.
        /// </summary>
        private void Leave()
        {
            _page?.Cancel();
            _page?.Dispose();
            _page = null;
        }

        /// <summary>
        /// Keeps the WebSocket of the open page and reloads its live data when an object changed.
        /// </summary>
        /// <param name="live">The addresses to load again.</param>
        /// <param name="token">Ends with the page.</param>
        /// <returns>A task that completes when the page is left.</returns>
        private async Task ListenAsync(string[] live, CancellationToken token)
        {
            using var socket = new ClientWebSocket();

            try
            {
                socket.Options.Cookies = _cookies;
                socket.Options.AddSubProtocol("wxmsg");
                await socket.ConnectAsync(new UriBuilder(new Uri(_root, "webexpress.webapp/ws/messagequeue")) { Scheme = "ws" }.Uri, token);
                await socket.SendAsync
                (
                    JsonSerializer.SerializeToUtf8Bytes(new { type = "webexpress.webapp.data.subscribe", domains = new[] { ObjectDomain } }),
                    WebSocketMessageType.Text, true, token
                );

                var reload = Task.CompletedTask;
                var pending = false;
                var buffer = new byte[16 * 1024];
                var message = new StringBuilder();

                while (true)
                {
                    var part = await socket.ReceiveAsync(buffer.AsMemory(), token);

                    if (part.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    message.Append(Encoding.UTF8.GetString(buffer, 0, part.Count));

                    if (!part.EndOfMessage)
                    {
                        continue;
                    }

                    var text = message.ToString();
                    message.Clear();

                    if (live.Length == 0 || pending || !text.Contains("data.changed", StringComparison.Ordinal) || !text.Contains(ObjectDomain, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    pending = true;
                    reload = Task.Run(async () =>
                    {
                        await Task.Delay(_coalesce, token);
                        pending = false;
                        await Task.WhenAll(live.Select(x => SendAsync(HttpMethod.Get, x, null, true, token)));
                    }, token);
                }
            }
            catch (OperationCanceledException)
            {
                // the page was left
            }
            catch (Exception exception) when (exception is WebSocketException or IOException or SocketException or ObjectDisposedException)
            {
                if (!token.IsCancellationRequested)
                {
                    _metrics.Fail("WebSocket: " + exception.GetBaseException().Message);
                }
            }
        }

        /// <summary>
        /// Sends a request and reads the whole answer.
        /// </summary>
        /// <param name="method">The method.</param>
        /// <param name="address">The address.</param>
        /// <param name="body">What is sent as JSON, or null.</param>
        /// <param name="refresh">Whether an open page refreshes itself.</param>
        /// <param name="token">Ends the run.</param>
        /// <returns>The answer, or null when the request failed.</returns>
        private async Task<string> SendAsync(HttpMethod method, string address, object body, bool refresh, CancellationToken token)
        {
            var started = Stopwatch.GetTimestamp();

            try
            {
                using var request = new HttpRequestMessage(method, address) { Content = body is null ? null : JsonContent.Create(body) };
                using var response = await _client.SendAsync(request, token);
                var answer = await response.Content.ReadAsStringAsync(token);

                _metrics.Count($"{method} {Shape(address)}", Stopwatch.GetElapsedTime(started), answer.Length, refresh);

                // the transition answers with the way back to the page
                if ((int)response.StatusCode < 400)
                {
                    return answer;
                }

                _metrics.Fail($"{(int)response.StatusCode} {method} {Shape(address)}");
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                _metrics.Fail($"timeout {method} {Shape(address)}");
            }
            catch (HttpRequestException exception)
            {
                _metrics.Fail($"{exception.HttpRequestError} {method} {Shape(address)}");
            }

            return null;
        }

        /// <summary>
        /// Measures how long the user waits.
        /// </summary>
        /// <param name="name">The name in the report.</param>
        /// <param name="write">Whether something is changed.</param>
        /// <param name="action">What the user waits for.</param>
        /// <returns>A task that completes with the action.</returns>
        private async Task MeasureAsync(string name, bool write, Func<Task> action)
        {
            var started = Stopwatch.GetTimestamp();

            await action();
            _metrics.Add(name, write, Stopwatch.GetElapsedTime(started));
        }

        /// <summary>
        /// Waits as long as it takes to read a page before something is changed on it.
        /// </summary>
        /// <param name="token">Ends the run.</param>
        /// <returns>A task that completes when the page is read.</returns>
        private Task ReadAsync(CancellationToken token) => Task.Delay(ThinkTime() / 2, token);

        /// <summary>
        /// Draws how long the user looks at a page: mostly short, sometimes long.
        /// </summary>
        /// <returns>The time.</returns>
        private TimeSpan ThinkTime() => TimeSpan.FromSeconds(Math.Clamp(-Math.Log(1 - _random.NextDouble()) * _think, 1, 4 * _think));

        /// <summary>
        /// Leaves keys and ids out of an address, so equal failures are counted together.
        /// </summary>
        /// <param name="address">The address.</param>
        /// <returns>The shape of the address.</returns>
        private static string Shape(string address)
        {
            var path = address.Split('?')[0];

            return string.Join('/', path.Split('/').Select(x => x.Any(char.IsAsciiLetterUpper) ? "{key}" : x));
        }
    }
}
