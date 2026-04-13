using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RimSuccession.Networking.DTOs;

namespace RimSuccession.Networking
{
    /// <summary>
    /// HTTP REST client for the succession server. All methods are async.
    /// Thread-safe — can be called from any thread. Caller must marshal results back to main thread.
    /// </summary>
    public class ApiClient
    {
        private readonly HttpClient _http;
        private string _baseUrl;
        private string _token;

        public ApiClient()
        {
            _http = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(5) // save uploads/downloads may be slow
            };
        }

        public void Configure(string baseUrl, string token)
        {
            _baseUrl = baseUrl?.TrimEnd('/') ?? "";
            _token = token;
        }

        public void SetToken(string token) => _token = token;

        public async Task<CreateRoomResponse> CreateRoomAsync(CreateRoomRequest req, CancellationToken ct = default)
        {
            return await PostJsonAsync<CreateRoomRequest, CreateRoomResponse>("/api/rooms", req, ct, authRequired: false);
        }

        public async Task<JoinRoomResponse> JoinRoomAsync(string roomCode, JoinRoomRequest req, CancellationToken ct = default)
        {
            return await PostJsonAsync<JoinRoomRequest, JoinRoomResponse>($"/api/rooms/{roomCode}/join", req, ct, authRequired: false);
        }

        public async Task<RoomInfoResponse> GetRoomAsync(string roomId, CancellationToken ct = default)
        {
            return await GetJsonAsync<RoomInfoResponse>($"/api/rooms/{roomId}", ct);
        }

        public async Task DeleteRoomAsync(string roomId, CancellationToken ct = default)
        {
            await SendAsync(HttpMethod.Delete, $"/api/rooms/{roomId}", null, ct);
        }

        public async Task UpdateSettingsAsync(string roomId, RoomSettings settings, CancellationToken ct = default)
        {
            var body = "{\"settings\":" + Json.Serialize(settings) + "}";
            await SendAsync(new HttpMethod("PATCH"), $"/api/rooms/{roomId}/settings",
                new StringContent(body, Encoding.UTF8, "application/json"), ct);
        }

        public async Task<StartGameResponse> StartGameAsync(string roomId, CancellationToken ct = default)
        {
            return await PostJsonAsync<object, StartGameResponse>($"/api/rooms/{roomId}/start", null, ct);
        }

        public async Task<TurnResponse> GetCurrentTurnAsync(string roomId, CancellationToken ct = default)
        {
            return await GetJsonAsync<TurnResponse>($"/api/rooms/{roomId}/turns/current", ct);
        }

        public async Task StartTurnAsync(string roomId, CancellationToken ct = default)
        {
            await SendAsync(HttpMethod.Post, $"/api/rooms/{roomId}/turns/start", null, ct);
        }

        public async Task<UploadSaveResponse> EndTurnAsync(string roomId, byte[] saveData, string filename,
            IProgress<long> progress = null, CancellationToken ct = default)
        {
            using (var content = new MultipartFormDataContent())
            using (var fileContent = new ByteArrayContent(saveData))
            {
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                content.Add(fileContent, "save", filename);

                using (var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + $"/api/rooms/{roomId}/turns/end"))
                {
                    req.Content = content;
                    AddAuth(req);

                    using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct))
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        EnsureSuccess(resp, body);
                        return Json.Deserialize<UploadSaveResponse>(body);
                    }
                }
            }
        }

        public async Task<byte[]> DownloadSaveAsync(string roomId, string turnId,
            IProgress<long> progress = null, CancellationToken ct = default)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, _baseUrl + $"/api/rooms/{roomId}/turns/{turnId}/save"))
            {
                AddAuth(req);
                using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        throw new ApiException((int)resp.StatusCode, body);
                    }

                    long? total = resp.Content.Headers.ContentLength;
                    using (var stream = await resp.Content.ReadAsStreamAsync())
                    using (var ms = new MemoryStream())
                    {
                        var buffer = new byte[81920];
                        long totalRead = 0;
                        int read;
                        while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                        {
                            ms.Write(buffer, 0, read);
                            totalRead += read;
                            progress?.Report(totalRead);
                        }
                        return ms.ToArray();
                    }
                }
            }
        }

        public async Task PostEventsAsync(string roomId, EventsRequest events, CancellationToken ct = default)
        {
            await PostJsonAsync<EventsRequest, object>($"/api/rooms/{roomId}/events", events, ct);
        }

        public async Task UploadScreenshotAsync(string roomId, byte[] pngData, string turnId = null, CancellationToken ct = default)
        {
            using (var content = new MultipartFormDataContent())
            using (var fileContent = new ByteArrayContent(pngData))
            {
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                content.Add(fileContent, "screenshot", "screenshot.png");

                if (!string.IsNullOrEmpty(turnId))
                {
                    content.Add(new StringContent(turnId), "turnId");
                }

                using (var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + $"/api/rooms/{roomId}/screenshots"))
                {
                    req.Content = content;
                    AddAuth(req);

                    using (var resp = await _http.SendAsync(req, ct))
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        EnsureSuccess(resp, body);
                    }
                }
            }
        }

        // Low-level helpers

        private async Task<TResp> GetJsonAsync<TResp>(string path, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, _baseUrl + path))
            {
                AddAuth(req);
                using (var resp = await _http.SendAsync(req, ct))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    EnsureSuccess(resp, body);
                    return Json.Deserialize<TResp>(body);
                }
            }
        }

        private async Task<TResp> PostJsonAsync<TReq, TResp>(string path, TReq data, CancellationToken ct, bool authRequired = true)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + path))
            {
                if (data != null)
                {
                    req.Content = new StringContent(Json.Serialize(data), Encoding.UTF8, "application/json");
                }
                if (authRequired) AddAuth(req);
                using (var resp = await _http.SendAsync(req, ct))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    EnsureSuccess(resp, body);
                    if (string.IsNullOrEmpty(body)) return default(TResp);
                    return Json.Deserialize<TResp>(body);
                }
            }
        }

        private async Task SendAsync(HttpMethod method, string path, HttpContent content, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(method, _baseUrl + path))
            {
                if (content != null) req.Content = content;
                AddAuth(req);
                using (var resp = await _http.SendAsync(req, ct))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    EnsureSuccess(resp, body);
                }
            }
        }

        private void AddAuth(HttpRequestMessage req)
        {
            if (!string.IsNullOrEmpty(_token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            }
        }

        private static void EnsureSuccess(System.Net.Http.HttpResponseMessage resp, string body)
        {
            if (!resp.IsSuccessStatusCode)
            {
                throw new ApiException((int)resp.StatusCode, body);
            }
        }
    }

    public class ApiException : Exception
    {
        public int StatusCode { get; }
        public string Body { get; }

        public ApiException(int statusCode, string body)
            : base($"API error {statusCode}: {body}")
        {
            StatusCode = statusCode;
            Body = body;
        }
    }
}
