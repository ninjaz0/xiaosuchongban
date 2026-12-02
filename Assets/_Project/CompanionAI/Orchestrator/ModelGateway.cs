using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Xiaosu.CompanionAI.LLM;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    internal sealed class ModelUnavailable : Exception
    {
        internal ModelUnavailable(string message) : base(message) { }
    }

    internal sealed class ModelGateway : IDisposable
    {
        [DataContract] private sealed class ModelsList { [DataMember(IsRequired = true)] public ModelId[] data { get; set; } }
        [DataContract] private sealed class ModelId { [DataMember(IsRequired = true)] public string id { get; set; } }

        private readonly Func<LlmEndpointConfig, ILLMProvider> factory;
        private readonly HttpClient local = Client(false);
        private readonly HttpClient cloud = Client(true);

        private readonly Func<string> resolveKey;
        internal ModelGateway(Func<LlmEndpointConfig, ILLMProvider> factory, Func<string> resolveKey = null)
        {
            this.factory = factory;
            this.resolveKey = resolveKey ?? (() => LocalSecretStore.ResolveApiKey(null, "XIAOSU_LLM_API_KEY", "xiaosuchongban.llm", null, out _));
        }
        private static HttpClient Client(bool proxy) => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = proxy })
            { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };

        internal static bool SameEndpoint(CompanionSettings a, CompanionSettings b) => a.LlmMode == b.LlmMode &&
            a.LocalBaseUrl == b.LocalBaseUrl && a.CloudBaseUrl == b.CloudBaseUrl && a.LocalModel == b.LocalModel && a.CloudModel == b.CloudModel;

        internal static ModelStatusView Status(CompanionSettings s)
        {
            bool offline = s.LlmMode == LlmMode.OfflineScripted;
            return new ModelStatusView { Mode = s.LlmMode, Ready = offline,
                Label = offline ? "离线脚本" : s.LlmMode == LlmMode.LocalOpenAiCompatible ? "本地模型 " + s.LocalModel : "云端联调 " + s.CloudModel,
                Message = offline ? "内置脚本可用。" : "尚未检查模型连通性。" };
        }

        internal static void ValidateSettings(CompanionSettings s)
        {
            if (!Enum.IsDefined(typeof(LlmMode), s.LlmMode) || !Enum.IsDefined(typeof(EvolutionMode), s.EvolutionMode))
                throw new ArgumentException("模型或演进模式无效。");
            foreach (var address in new[] { s.LocalBaseUrl, s.CloudBaseUrl })
            {
                if (string.IsNullOrWhiteSpace(address)) continue;
                if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !PlainHttpUrl(uri))
                    throw new ArgumentException("请填写不含密钥、查询参数和账户信息的 HTTP(S) 服务地址。");
            }
        }
        private static bool PlainHttpUrl(Uri uri) => (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
            uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.Host.Length > 0;

        private static LlmEndpointConfig Endpoint(CompanionSettings s)
        {
            bool isLocal = s.LlmMode == LlmMode.LocalOpenAiCompatible;
            string address = isLocal ? s.LocalBaseUrl : s.CloudBaseUrl;
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !PlainHttpUrl(uri))
                throw new ModelUnavailable("请在设置中填写有效的模型服务地址。");
            if (isLocal && !uri.IsLoopback) throw new ModelUnavailable("本地模式只连接本机的回环地址。请检查本地服务地址。");
            if (!isLocal && uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback) throw new ModelUnavailable("云端服务地址需要使用 HTTPS。");
            string name = isLocal ? s.LocalModel : s.CloudModel;
            if (string.IsNullOrWhiteSpace(name)) throw new ModelUnavailable("请在设置中填写已安装或已开通的模型名称。");
            string root = uri.AbsoluteUri.TrimEnd('/');
            const string suffix = "/chat/completions";
            if (root.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) root = root.Substring(0, root.Length - suffix.Length);
            return new LlmEndpointConfig { Model = name.Trim(), BaseUrl = root,
                ProviderKind = isLocal ? LlmProviderKind.LocalOpenAiCompatible : LlmProviderKind.CloudOpenAiCompatible };
        }

        private async Task<string> Key(LlmMode mode, CancellationToken token)
        {
            if (mode != LlmMode.CloudOpenAiCompatible) return null;
            token.ThrowIfCancellationRequested();
            // LocalSecretStore's OS lookup is synchronous. Cancellation detaches it from this turn.
            var lookup = Task.Run(resolveKey, token);
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => cancelled.TrySetResult(true));
            await Task.WhenAny(lookup, cancelled.Task).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            string key = await lookup.ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(key)) throw new ModelUnavailable("云端模式缺少密钥。请设置 XIAOSU_LLM_API_KEY 或钥匙串中的 xiaosuchongban.llm。");
            return key;
        }

        internal async Task<ILLMProvider> Open(CompanionSettings s, CancellationToken token)
        {
            var config = Endpoint(s);
            token.ThrowIfCancellationRequested();
            if (factory != null) return factory(config);
            string key = await Key(s.LlmMode, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new OpenAiChatCompletionsProvider(config, () => key, s.LlmMode == LlmMode.LocalOpenAiCompatible ? local : cloud);
        }

        internal static string Failure(LlmMode mode, LlmErrorKind kind)
        {
            string source = mode == LlmMode.LocalOpenAiCompatible ? "本地模型" : "云端模型";
            return kind switch {
                LlmErrorKind.AuthenticationError => source + "未通过身份验证，请检查密钥与访问权限。",
                LlmErrorKind.Timeout => source + "响应超时，请检查服务后重试。",
                LlmErrorKind.ProtocolError => source + "没有返回有效的流式回复，请检查 OpenAI 兼容配置。",
                LlmErrorKind.RateLimitError => source + "请求过于频繁，请稍后再试。",
                _ => source + "请求失败，请确认服务已启动、地址与模型名称正确后重试。" };
        }

        internal async Task<ModelCheckResult> Check(CompanionSettings s, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            var result = new ModelCheckResult();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                token.ThrowIfCancellationRequested();
                if (s.LlmMode == LlmMode.OfflineScripted) { result.Ok = true; result.Message = "内置离线脚本可用。"; }
                else
                {
                    string key = await Key(s.LlmMode, limit.Token).ConfigureAwait(false);
                    var config = Endpoint(s);
                    var client = s.LlmMode == LlmMode.LocalOpenAiCompatible ? local : cloud;
                    using var request = new HttpRequestMessage(HttpMethod.Get, config.BaseUrl + "/models");
                    if (key != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, limit.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new ModelUnavailable("模型服务返回 HTTP " + (int)response.StatusCode + "，请检查地址和访问权限。");
                    var list = CompanionJson.Decode<ModelsList>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    result.Ok = list.data != null && list.data.Any(m => m?.id == config.Model);
                    result.Message = result.Ok ? "服务可达，已找到所选模型。" : "服务可达，但列表中没有所选模型，请核对名称。";
                }
                limit.Token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { result.Ok = false; result.Message = "模型检查超时（3 秒），请确认服务已启动。"; }
            catch (ModelUnavailable ex) { result.Message = ex.Message; }
            catch (FormatException) { result.Message = "模型列表格式无效，请检查 OpenAI 兼容服务地址。"; }
            catch (HttpRequestException) { result.Message = Failure(s.LlmMode, LlmErrorKind.NetworkUnreachable); }
            token.ThrowIfCancellationRequested();
            result.LatencyMs = watch.Elapsed.TotalMilliseconds;
            return result;
        }

        public void Dispose() { local.Dispose(); cloud.Dispose(); }
    }

    public sealed partial class CompanionService
    {
        private CancellationTokenSource activeCheck;

        private static void CancelCheck(CancellationTokenSource check)
        {
            try { check?.Cancel(); }
            catch (ObjectDisposedException) { /* The previous check already returned. */ }
        }

        public async Task<ModelCheckResult> CheckModelAsync(CancellationToken cancellationToken)
        {
            using var linked = Link(cancellationToken);
            CompanionSettings settings;
            CancellationTokenSource previous;
            lock (gate)
            {
                settings = data.Settings.Clone();
                previous = activeCheck;
                activeCheck = linked;
            }
            CancelCheck(previous);
            try
            {
                var check = await models.Check(settings, linked.Token).ConfigureAwait(false);
                lock (gate)
                {
                    linked.Token.ThrowIfCancellationRequested();
                    if (activeCheck == linked && ModelGateway.SameEndpoint(data.Settings, settings))
                    { model.Ready = check.Ok; model.Message = check.Message; }
                }
                Publish();
                return check;
            }
            finally { lock (gate) { if (activeCheck == linked) activeCheck = null; } }
        }
    }
}
