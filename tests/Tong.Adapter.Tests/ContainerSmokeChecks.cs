using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Lagrange.Core.Common;
using Lagrange.Milky.Serialization;

internal static class ContainerSmokeChecks
{
    // Runs only inside the published image with --network none. All identities are synthetic.
    public static async Task<int> RunAsync()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/local/bin/lagrange-milky"))
            throw new InvalidOperationException("Container smoke requires the built Milky image");

        using var portReservation = new TcpListener(IPAddress.Loopback, 0);
        portReservation.Start();
        int port = ((IPEndPoint)portReservation.LocalEndpoint).Port;
        portReservation.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        string? deviceId = null;
        string? syntheticKeystore = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var start = new ProcessStartInfo("/usr/local/bin/lagrange-milky")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.Environment["Lagrange__Protocol__Signer__BaseUrl"] = $"http://127.0.0.1:{port}/api/";
            start.Environment["Lagrange__Protocol__Signer__Token"] = "synthetic-access-token";
            start.Environment["Lagrange__Login__Uin"] = "123456789";
            start.Environment["Milky__AccessToken"] = "synthetic-milky-token";
            start.Environment["LAGRANGE_LOGIN_MODE"] = attempt == 2 ? "fresh" : "resume";
            using var child = Process.Start(start) ?? throw new Exception("Cannot start container entrypoint");
            Task<string> output = child.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> error = child.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                Task<HttpListenerContext> request = listener.GetContextAsync().WaitAsync(timeout.Token);
                Task exited = child.WaitForExitAsync(timeout.Token);
                if (await Task.WhenAny(request, exited) == exited && !request.IsCompletedSuccessfully)
                    throw new Exception("Milky exited before contacting the synthetic signer: " + await output + await error);
                var context = await request;
                Check(context.Request.HttpMethod == "POST" && context.Request.Url!.AbsolutePath == "/api/tong/v1/contexts",
                    "The production entrypoint must use the Tong lifecycle provider");
                Check(context.Request.Headers["Authorization"] == "Bearer synthetic-access-token", "Environment signer token");
                var body = await JsonNode.ParseAsync(context.Request.InputStream, cancellationToken: timeout.Token);
                string expectedFlow = attempt == 1 ? "easy" : "qr";
                Check(body!.AsObject().Count == 3 && body["flow"]!["kind"]!.GetValue<string>() == expectedFlow
                    && body["sdk"]!["kind"]!.GetValue<string>() == "login_service", "Fresh signing SDK without importing tickets");
                Check(body["flow"]![attempt == 1 ? "uin" : "configured_uin"]!.GetValue<long>() == 123456789,
                    "Environment account and cached identity");
                string currentDevice = body["device_id"]!.GetValue<string>();
                if (attempt == 1) Check(currentDevice == deviceId, "Resume preserves the local device binding");
                if (attempt == 2) Check(currentDevice != deviceId, "Explicit fresh login creates a new device");
                deviceId ??= currentDevice;
                byte[] rejected = Encoding.UTF8.GetBytes("{\"code\":1401,\"message\":\"ACCESS_TOKEN_INVALID\",\"value\":null}");
                context.Response.StatusCode = 401;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = rejected.Length;
                await context.Response.OutputStream.WriteAsync(rejected, timeout.Token);
                context.Response.Close();
                await exited;
                Check(child.ExitCode != 0 && ((await output) + (await error)).Contains("ACCESS_TOKEN_INVALID", StringComparison.Ordinal),
                    "Authentication failure must stop startup before QQ transport");

                const string current = "/data/session";
                Check(File.Exists(Path.Combine(current, "appsettings.json")), "Persistent configuration copied");
                string config = await File.ReadAllTextAsync("/data/appsettings.json", timeout.Token);
                Check(!config.Contains("synthetic-access-token", StringComparison.Ordinal)
                    && !config.Contains("synthetic-milky-token", StringComparison.Ordinal), "Environment tokens must not be persisted");
                string keystorePath = Path.Combine(current, "123456789.ks");
                if (attempt == 0)
                {
                    var keystore = BotKeystore.CreateEmpty();
                    keystore.Guid = Convert.FromHexString(deviceId);
                    keystore.Uin = 123456789;
                    keystore.Uid = "u_synthetic_cached_identity";
                    keystore.WLoginSigs.A1 = [1, 2, 3, 4];
                    keystore.WLoginSigs.A2 = [5, 6];
                    keystore.WLoginSigs.D2 = [7, 8];
                    syntheticKeystore = Serializer.JsonSerialize(keystore);
                    await File.WriteAllTextAsync(keystorePath, syntheticKeystore, timeout.Token);
                }
                else if (attempt == 1)
                {
                    Check(await File.ReadAllTextAsync(keystorePath, timeout.Token) == syntheticKeystore,
                        "Failed remote authentication must preserve local tickets");
                }
                else
                {
                    Check(!File.Exists(keystorePath), "Fresh login must not reload archived tickets");
                    string archive = Directory.GetDirectories("/data/sessions").Single();
                    Check(await File.ReadAllTextAsync(Path.Combine(archive, "session", "123456789.ks"), timeout.Token) == syntheticKeystore,
                        "Explicit fresh mode archives tickets without deleting or overwriting them");
                }
            }
            finally
            {
                if (!child.HasExited)
                {
                    child.Kill(entireProcessTree: true);
                    await child.WaitForExitAsync(CancellationToken.None);
                }
            }
        }
        return 3;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
