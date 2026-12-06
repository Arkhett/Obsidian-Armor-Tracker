using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ObsidianTracker.Api
{
    /// <summary>
    /// Raw GET calls to api.guildwars2.com with the Blish subtoken. Core parses the API's own JSON,
    /// so the module fetches JSON instead of Gw2Sharp models.
    /// </summary>
    internal sealed class ApiClient : IDisposable
    {
        private const string Base = "https://api.guildwars2.com";
        private const int MaxIdsPerCall = 200;

        private readonly HttpClient _http;

        public ApiClient()
        {
            // .NET Framework may still default to TLS 1.0; the API needs 1.2.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // No schema version header: Core expects the API's default response format.
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        }

        public string Token { get; set; }

        /// <summary>GETs one path; returns null when the API answers 404 (e.g. none of the ids exist or have progress).</summary>
        public async Task<JToken> GetAsync(string pathAndQuery, bool auth = true)
        {
            using (var msg = new HttpRequestMessage(HttpMethod.Get, Base + pathAndQuery))
            {
                if (auth && !string.IsNullOrEmpty(Token)) msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
                using (var res = await _http.SendAsync(msg).ConfigureAwait(false))
                {
                    if (res.StatusCode == HttpStatusCode.NotFound) return null;
                    var body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    // 206 = some ids were invalid; the body still holds the valid ones.
                    if (!res.IsSuccessStatusCode && res.StatusCode != (HttpStatusCode)206)
                        throw new HttpRequestException($"{pathAndQuery.Split('?')[0]}: HTTP {(int)res.StatusCode} {Trim(body)}");
                    return JToken.Parse(body);
                }
            }
        }

        /// <summary>GETs <paramref name="path"/>?ids=... in chunks of 200 and joins the arrays.</summary>
        public async Task<JArray> GetManyAsync(string path, IEnumerable<int> ids, bool auth = true)
        {
            var all = ids.Distinct().ToList();
            var chunks = new List<Task<JToken>>();
            for (var i = 0; i < all.Count; i += MaxIdsPerCall)
                chunks.Add(GetAsync(path + "?ids=" + string.Join(",", all.Skip(i).Take(MaxIdsPerCall)), auth));
            var output = new JArray();
            foreach (var t in await Task.WhenAll(chunks).ConfigureAwait(false))
                if (t is JArray a) foreach (var x in a) output.Add(x);
            return output;
        }

        private static string Trim(string s) => s == null ? "" : s.Length > 200 ? s.Substring(0, 200) : s;

        public void Dispose() => _http.Dispose();
    }
}
