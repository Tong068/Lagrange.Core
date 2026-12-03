using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Tong.Sign.MacOS;

public interface IMacQqSecurityTransport
{
    Task<byte[]> ExchangeAsync(MacSecurityPacket packet, CancellationToken cancellationToken);
}
public sealed record MacSecurityPacket(string Command, int Sequence, byte[] Body, byte[] Sign, byte[] Token, byte[] Extra);
public sealed record MacSignature(byte[] Sign, byte[] Token, byte[] Extra);
public sealed record MacSdkStatus(bool Closed, bool TokenReady, uint ShortMode, ulong Generation, string[] Commands);
public sealed class MacSdkException(string code, int status = 0, Exception? inner = null) : Exception(code, inner)
{
    public int Status { get; } = status;
}

// Application-owned lane. No QQ credentials, peers, entropy or token imports.
public sealed class TongMacSdkClient : IDisposable
{
    public const string Qua = "V1_MAC_NQ_7.0.3_54395_GW_B";
    public const string Profile = "macos-x64-7.0.3-54395";
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lane = new(1, 1);
    private string? _context;
    private bool _uncertain;
    private (string Path, string Key, string Body)? _pendingHttp;
    private bool _disposed;
    public string? DeviceGuid { get; private set; }
    public string? BootId { get; private set; }
    public ulong Generation { get; private set; }
    public bool HasContext => _context is not null;
    public bool OutcomeUnknown => _uncertain;

    public TongMacSdkClient(string baseUrl, string accessToken, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = NormalizeBaseUrl(baseUrl);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        _http.Timeout = TimeSpan.FromSeconds(20);
    }
    public static Uri NormalizeBaseUrl(string url)
    {
        var uri = new Uri(url, UriKind.Absolute);
        if (uri.Scheme is not ("http" or "https") || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            throw new ArgumentException("MACOS_BASE_URL_INVALID");
        string path = uri.AbsolutePath.TrimEnd('/');
        if (path is not ("" or "/api")) throw new ArgumentException("MACOS_BASE_URL_REQUIRES_ROOT_OR_API");
        return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/api/");
    }
    private string ContextPath => _context is null ? throw new MacSdkException("MACOS_CONTEXT_REQUIRED") : $"tong/macos/v1/contexts/{_context}";
    private string Actions => ContextPath + "/actions";
    private static string Text(JsonNode value, string key) => value[key]?.GetValue<string>() ?? throw new HttpRequestException("MACOS_HTTP_FIELD_MISSING");

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var result = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct)) ?? throw new HttpRequestException("MACOS_HTTP_EMPTY");
        if (!response.IsSuccessStatusCode || result["code"]?.GetValue<int>() != 0)
            throw new MacSdkException(result["message"]?.GetValue<string>() ?? "MACOS_HTTP_REJECTED", (int)response.StatusCode);
        return result["value"] ?? throw new HttpRequestException("MACOS_HTTP_NO_VALUE");
    }
    private async Task<JsonNode> CallAsync(string path, JsonObject input, CancellationToken ct)
    {
        string key = Guid.NewGuid().ToString("N");
        string body = input.ToJsonString();
        _pendingHttp = (path, key, body);
        for (int attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            request.Headers.Add("idempotency-key", key);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            try
            {
                using var response = await _http.SendAsync(request, ct);
                var value = await ReadAsync(response, ct);
                _pendingHttp = null;
                return value;
            }
            catch (MacSdkException) { _pendingHttp = null; throw; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                if (attempt == 0 && !ct.IsCancellationRequested) continue;
                _uncertain = true;
                throw new MacSdkException("MACOS_HTTP_OUTCOME_UNKNOWN", 0, e);
            }
        }
    }
    private async Task<T> Serialized<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await _lane.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_uncertain) throw new MacSdkException("MACOS_HTTP_OUTCOME_UNKNOWN");
            return await action();
        }
        finally { _lane.Release(); }
    }
    public Task CreateAsync(string deviceId, CancellationToken ct = default) => Serialized(async () =>
    {
        if (_context is not null) throw new MacSdkException("MACOS_CONTEXT_EXISTS");
        var value = await CallAsync("tong/macos/v1/contexts", new() { ["device_id"] = deviceId }, ct);
        AcceptCreated(value);
        return true;
    }, ct);
    private void AcceptCreated(JsonNode value)
    {
        _context = Text(value, "context_id");
        if (Text(value, "qua") != Qua || Text(value, "profile") != Profile) throw new MacSdkException("MACOS_SERVICE_PROFILE_MISMATCH");
        DeviceGuid = Text(value, "guid");
        if (DeviceGuid.Length != 32 || !DeviceGuid.All(Uri.IsHexDigit)) throw new MacSdkException("MACOS_DEVICE_GUID_INVALID");
        BootId = Text(value, "boot_id");
        Generation = value["connection_generation"]!.GetValue<ulong>();
    }
    // Reconcile the exact unresolved HTTP operation. The caller fences the QQ
    // connection afterwards; a recovered next/sign reply is never dispatched.
    public async Task ReconcileAsync(CancellationToken ct = default)
    {
        await _lane.WaitAsync(ct);
        try
        {
            if (!_uncertain || _pendingHttp is not { } pending) return;
            using var request = new HttpRequestMessage(HttpMethod.Post, pending.Path);
            request.Headers.Add("idempotency-key", pending.Key);
            request.Content = new StringContent(pending.Body, Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct);
            try
            {
                var value = await ReadAsync(response, ct);
                if (pending.Path.EndsWith("/contexts", StringComparison.Ordinal)) AcceptCreated(value);
                if (JsonNode.Parse(pending.Body)?["op"]?.GetValue<string>() == "close") _context = null;
            }
            catch (MacSdkException e) when (e.Status != 0)
            {
                if (e.Status == 404) _context = null;
                _pendingHttp = null;
                _uncertain = false;
                if (e.Status != 404) throw;
            }
            _pendingHttp = null;
            _uncertain = false;
        }
        finally { _lane.Release(); }
    }
    public Task ForgetMissingContextAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        using var response = await _http.GetAsync(ContextPath, ct);
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound) throw new MacSdkException("MACOS_CONTEXT_NOT_MISSING");
        _context = null; return true;
    }, ct);
    public Task<MacSdkStatus> StatusAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        using var response = await _http.GetAsync(ContextPath, ct);
        var v = await ReadAsync(response, ct);
        return new MacSdkStatus(v["closed"]!.GetValue<bool>(), v["token_ready"]!.GetValue<bool>(), v["short_mode"]!.GetValue<uint>(),
            v["connection_generation"]!.GetValue<ulong>(), v["configured_commands"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
    }, ct);
    public Task UpdateIdentityAsync(string uin, CancellationToken ct = default) => Serialized(async () =>
    { await CallAsync(Actions, new() { ["op"] = "identity", ["uin"] = uin }, ct); return true; }, ct);

    // Poll owns the opaque handle. Timeout/cancel leaves it pending at the SDK;
    // only connection reset/expiry retires it. Never resend the QQ request.
    public Task<bool> PollAsync(int sequence, IMacQqSecurityTransport transport, CancellationToken ct = default) => Serialized(async () =>
    {
        var value = await CallAsync(Actions, new() { ["op"] = "next", ["seq"] = sequence }, ct);
        var request = value["request"];
        if (request is null) return false;
        if (request["seq"]!.GetValue<int>() != sequence || request["connection_generation"]!.GetValue<ulong>() != Generation)
            throw new MacSdkException("MACOS_SECURITY_BINDING_MISMATCH");
        byte[] Hex(string key) => Convert.FromHexString(Text(request, key));
        var packet = new MacSecurityPacket(Text(request, "command"), sequence, Hex("body"), Hex("sign"), Hex("token"), Hex("extra"));
        byte[] response = await transport.ExchangeAsync(packet, ct);
        var complete = await CallAsync(Actions, new() { ["op"] = "complete", ["handle"] = Text(request, "handle"), ["response"] = Convert.ToHexString(response) }, ct);
        if (complete["authenticated"]?.GetValue<bool>() != true) throw new MacSdkException("MACOS_RESPONSE_NOT_AUTHENTICATED");
        return true;
    }, ct);
    public Task<MacSignature> SignAsync(string command, int sequence, ReadOnlyMemory<byte> body, CancellationToken ct = default) => Serialized(async () =>
    {
        var value = await CallAsync(Actions, new() { ["op"] = "sign", ["seq"] = sequence, ["command"] = command, ["body"] = Convert.ToHexString(body.Span) }, ct);
        if (value["seq"]!.GetValue<int>() != sequence || value["connection_generation"]!.GetValue<ulong>() != Generation)
            throw new MacSdkException("MACOS_SIGN_BINDING_MISMATCH");
        byte[] Hex(string key) => Convert.FromHexString(Text(value, key));
        return new MacSignature(Hex("sign"), Hex("token"), Hex("extra"));
    }, ct);
    public Task ResetConnectionAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        var v = await CallAsync(Actions, new() { ["op"] = "connection_reset" }, ct);
        Generation = v["connection_generation"]!.GetValue<ulong>(); return true;
    }, ct);
    public Task CloseAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        if (_context is null) return true;
        await CallAsync(Actions, new() { ["op"] = "close" }, ct); _context = null; return true;
    }, ct);
    public void Dispose() { if (_disposed) return; _disposed = true; _http.Dispose(); }
}
