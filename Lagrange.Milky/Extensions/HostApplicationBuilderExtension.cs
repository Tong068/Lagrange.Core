using System;
using System.IO;
using Lagrange.Core.Common;
using Lagrange.Core.Common.Interface;
using Lagrange.Core.Events.EventArgs;
using Lagrange.Milky.Api;
using Lagrange.Milky.Api.Extensions;
using Lagrange.Milky.Caching;
using Lagrange.Milky.Captcha;
using Lagrange.Milky.Configurations;
using Lagrange.Milky.Converters;
using Lagrange.Milky.Events;
using Lagrange.Milky.Events.Extensions;
using Lagrange.Milky.Http;
using Lagrange.Milky.Logging;
using Lagrange.Milky.Login;
using Lagrange.Milky.Serialization;
using Lagrange.Milky.Signing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Lagrange.Milky.Extensions;

public static class HostApplicationBuilderExtension
{
    public static HostApplicationBuilder ConfigureLagrange(this HostApplicationBuilder builder)
    {
        var configuration = builder.Configuration.GetRequiredSection("Lagrange").Get<LagrangeConfiguration>()
            ?? throw new Exception("Failed to load 'Lagrange' configuration");
        builder.Services.AddSingleton(configuration);

        if (configuration.Protocol.Signer.TongMacSdk)
        {
            if (configuration.Protocol.Signer.TongLifecycle || configuration.Protocol.Platform != Platform.MacOS
                || configuration.Protocol.Signer.ProxyUrl != null)
                throw new NotSupportedException("TONG_MAC_CONFIGURATION_MISMATCH");
            var profile = configuration.Protocol.AppInfo ?? TongMacProfile.AppInfo;
            TongMacProfile.Validate(Protocols.MacOs, profile);
            builder.Services.AddSingleton<BotSignProvider>(sp =>
            {
                string root = sp.GetRequiredService<IHostEnvironment>().ContentRootPath;
                bool exists = File.Exists(Path.Combine(root, $"{configuration.Login.Uin}.ks"));
                return new TongMacSignProvider(configuration.Protocol.Signer.BaseUrl, configuration.Protocol.Signer.Token,
                    configuration.Protocol.Signer.DeviceId ?? throw new InvalidOperationException("TONG_MAC_DEVICE_ID_REQUIRED"),
                    configuration.Login.Uin, newDevice: !exists);
            });
        }
        else if (configuration.Protocol.Signer.TongLifecycle)
        {
            if (configuration.Protocol.Signer.ProxyUrl != null) throw new NotSupportedException("Tong.sign local bridge does not use ProxyUrl");
            builder.Services.AddSingleton<BotSignProvider>(new TongSignProvider(configuration.Protocol.Signer.NormalizedBaseUrl,
                configuration.Protocol.Signer.Token, configuration.Login.Uin));
        }
        else builder.Services.TryAddSingleton<BotSignProvider, HttpSigner>();
        builder.Services.AddSingleton(sp =>
        {
            var environment = sp.GetRequiredService<IHostEnvironment>();

            var config = new BotConfig
            {
                Protocol = (Protocols)configuration.Protocol.Platform,
                LogLevel = LogLevel.Trace,
                AutoReconnect = configuration.Server.AutoReconnect,
                UseIPv6Network = configuration.Server.UseIPv6Network,
                GetOptimumServer = configuration.Server.GetOptimumServer,
                AutoReLogin = configuration.Login.AutoReLogin,
                SignProvider = sp.GetRequiredService<BotSignProvider>(),
            };

            string ksPath = Path.Combine(environment.ContentRootPath, $"{configuration.Login.Uin}.ks");
            if (configuration.Protocol.Signer.TongMacSdk && File.Exists(ksPath) && !OperatingSystem.IsWindows()
                && (File.GetUnixFileMode(ksPath) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
                throw new InvalidOperationException("TONG_MAC_CACHE_PERMISSIONS: set the existing cache to mode 0600 before starting");
            var ks = File.Exists(ksPath)
                ? Serializer.JsonDeserialize<BotKeystore>(File.ReadAllText(ksPath))
                    ?? throw new Exception("Failed to deserialize BotKeystore")
                : BotKeystore.CreateEmpty();

            var appInfo = configuration.Protocol.AppInfo
                ?? (configuration.Protocol.Signer.TongMacSdk ? TongMacProfile.AppInfo
                    : configuration.Protocol.Signer.TongLifecycle ? TongSignProvider.Profile54395
                    : BotAppInfo.ProtocolToAppInfo[(Protocols)configuration.Protocol.Platform]);

            return BotFactory.Create(config, ks, appInfo);
        });

        if (configuration.Login.UseOnlineCaptchResolver)
        {
            builder.Services.AddSingleton<ICaptchaResolver, OnlineCaptchaResolver>();
        }
        else builder.Services.AddSingleton<ICaptchaResolver, OnlineCaptchaResolver>();

        builder.Services.AddHostedService<LagrangeLoggingService>();
        builder.Services.AddHostedService<LoginService>();

        return builder;
    }

    public static HostApplicationBuilder ConfigureMilky(this HostApplicationBuilder builder)
    {
        var configuration = builder.Configuration.GetRequiredSection("Milky").Get<MilkyConfiguration>()
            ?? throw new Exception("Failed to load 'Milky' configuration");
        builder.Services.AddSingleton(configuration);

        builder.Services.AddSingleton<MessageCache>();
        builder.Services.AddHostedService<CacheService>();

        builder.Services.AddSingleton<MilkyConverter>();
        builder.Services.AddSingleton<ResourceConverter>();

        builder.Services.AddApiHandlers();
        builder.Services.AddEventConverters();

        builder.Services.AddHostedService<HttpService>();

        if (configuration.Api.Http != null)
        {
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHttpHandler, HttpApiHandler>(sp
                => ActivatorUtilities.CreateInstance<HttpApiHandler>(sp, configuration.Api.Http)
            ));
        }

        if (configuration.Event.WebSocket?.Enabled ?? false)
        {
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHttpHandler, WebSocketEventHandler>(sp
                => ActivatorUtilities.CreateInstance<WebSocketEventHandler>(sp, configuration.Event.WebSocket)
            ));
        }
        if (configuration.Event.SSE?.Enabled ?? false)
        {
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHttpHandler, SSEEventHandler>(sp
                => ActivatorUtilities.CreateInstance<SSEEventHandler>(sp, configuration.Event.SSE)
            ));
        }
        if (configuration.Event.WebHook?.Enabled ?? false)
        {
            builder.Services.AddHostedService(sp
                => ActivatorUtilities.CreateInstance<WebHookEventHandler>(sp, configuration.Event.WebHook)
            );
        }

        return builder;
    }
}
