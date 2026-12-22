using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub;
using Credfeto.Dispatcher.GitHub.Configuration;
using Credfeto.Dispatcher.Server.Mcp;
using Credfeto.Dispatcher.Shared;
using Credfeto.Dispatcher.Shared.Middleware;
using Credfeto.Dispatcher.Storage;
using Credfeto.Dispatcher.Storage.Configuration;
using Credfeto.Dispatcher.Storage.InMemory;
using Credfeto.Services.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;

namespace Credfeto.Dispatcher.Server.Helpers;

public static class ServerStartup
{
    private const int HTTP_PORT = 8080;
    private const int HTTPS_PORT = 8081;
    private const int H2_PORT = 0;
    private const string DATABASE_SECTION = "DatabaseConfiguration";
    private const string GIT_HUB_SECTION = "GitHub";

    public static void SetThreads(int minThreads)
    {
        ThreadPool.GetMinThreads(out int minWorker, out int minIoc);
        Console.WriteLine($"Min worker threads {minWorker}, Min IOC threads {minIoc}");

        if (minWorker < minThreads && minIoc < minThreads)
        {
            Console.WriteLine($"Setting min worker threads {minThreads}, Min IOC threads {minThreads}");
            ThreadPool.SetMinThreads(workerThreads: minThreads, completionPortThreads: minThreads);
        }
        else if (minWorker < minThreads)
        {
            Console.WriteLine($"Setting min worker threads {minThreads}, Min IOC threads {minIoc}");
            ThreadPool.SetMinThreads(workerThreads: minThreads, completionPortThreads: minIoc);
        }
        else if (minIoc < minThreads)
        {
            Console.WriteLine($"Setting min worker threads {minWorker}, Min IOC threads {minThreads}");
            ThreadPool.SetMinThreads(workerThreads: minWorker, completionPortThreads: minThreads);
        }

        ThreadPool.GetMaxThreads(out int maxWorker, out int maxIoc);
        Console.WriteLine($"Max worker threads {maxWorker}, Max IOC threads {maxIoc}");
    }

    public static WebApplication CreateApp(IReadOnlyList<string> args)
    {
        string configPath = ApplicationConfigLocator.ConfigurationFilesPath;

        WebApplication app = WebApplication
            .CreateSlimBuilder([.. args])
            .ConfigureSettings(configPath: configPath)
            .ConfigureServices()
            .ConfigureAppHost()
            .ConfigureWebHost(configPath: configPath)
            .Build();

        // Must happen here - synchronously, before app.RunAsync() - not via the IRunOnStartup /
        // StartupService mechanism used elsewhere in this method. StartupService is itself a
        // BackgroundService, so IRunOnStartup.StartAsync calls race Kestrel and every other
        // hosted service's first tick rather than blocking them; a snapshot load needs to
        // complete before the first /priorities request or WorkItemScannerService's first tick
        // can observe the store, which only this synchronous, pre-RunAsync placement guarantees.
        // Every provider registers IDispatcherStoreSnapshotLoader - a no-op under
        // DatabaseProvider.SqlServer - so ServerStartup doesn't need to branch on which provider
        // is configured, and a missing registration fails loudly instead of silently skipping.
        app.Services.GetRequiredService<IDispatcherStoreSnapshotLoader>().LoadSnapshot();

        app.Use(AddVersionHeaderAsync);
        app.UseMiddleware<ServerHeaderMiddleware>();

        app.MapEndpoints();

        return app;
    }

    private static Task AddVersionHeaderAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers["X-Version"] = VersionInformation.Version;

        return next(context);
    }

    private static WebApplicationBuilder ConfigureAppHost(this WebApplicationBuilder builder)
    {
        builder.Host.UseWindowsService().UseSystemd();

        return builder;
    }

    private static WebApplicationBuilder ConfigureServices(this WebApplicationBuilder builder)
    {
        IConfigurationSection snapshotSection = builder.Configuration.GetSection("Snapshot");
        DatabaseConfiguration databaseConfiguration = builder
            .Configuration.GetSection(DATABASE_SECTION)
            .Get<DatabaseConfiguration>()
            ?? new();

        builder
            .Services.AddValidatedOptions(builder.Configuration)
            .Configure<SnapshotOptions>(snapshotSection)
            .AddRunOnStartupServices()
            .AddStorage(databaseConfiguration)
            .AddGitHub()
            .AddResources()
            .AddDispatcherMcp()
            .ConfigureHttpJsonOptions(options =>
                options.SerializerOptions.TypeInfoResolverChain.Insert(index: 0, item: AppJsonContexts.Default)
            );

        return builder;
    }

    public static IServiceCollection AddValidatedOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseConfiguration>().Bind(configuration.GetSection(DATABASE_SECTION)).ValidateOnStart();
        services.AddOptions<GitHubOptions>().Bind(configuration.GetSection(GIT_HUB_SECTION)).ValidateOnStart();

        return services;
    }

    private static WebApplicationBuilder ConfigureSettings(this WebApplicationBuilder builder, string configPath)
    {
        builder.Configuration.Sources.Clear();
        builder
            .Configuration.SetBasePath(configPath)
            .AddJsonFile(path: "appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile(path: "appsettings-local.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables();

        return builder;
    }

    private static WebApplicationBuilder ConfigureWebHost(this WebApplicationBuilder builder, string configPath)
    {
        builder
            .WebHost.UseKestrel(options: options =>
                SetKestrelOptions(
                    options: options,
                    httpPort: HTTP_PORT,
                    httpsPort: HTTPS_PORT,
                    h2Port: H2_PORT,
                    configurationFilesPath: configPath
                )
            )
            .UseSetting(key: WebHostDefaults.SuppressStatusMessagesKey, value: "True")
            .ConfigureLogging(
                (context, logger) => ConfigureLogging(logger: logger, configuration: context.Configuration)
            );

        return builder;
    }

    [SuppressMessage(
        category: "Microsoft.Reliability",
        checkId: "CA2000:DisposeObjectsBeforeLosingScope",
        Justification = "Lives for program lifetime"
    )]
    [SuppressMessage(
        category: "SmartAnalyzers.CSharpExtensions.Annotations",
        checkId: "CSE007:DisposeObjectsBeforeLosingScope",
        Justification = "Lives for program lifetime"
    )]
    private static void ConfigureLogging(ILoggingBuilder logger, IConfiguration configuration)
    {
        // Serilog applies the Logging:LogLevel levels (LogLevelConfiguration), so let every level through to it.
        logger.ClearProviders().SetMinimumLevel(LogLevel.Trace).AddSerilog(CreateLogger(configuration), dispose: true);
    }

    private static Logger CreateLogger(IConfiguration configuration)
    {
        return new LoggerConfiguration()
            .ApplyLogLevels(configuration)
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithProcessId()
            .Enrich.WithThreadId()
            .Enrich.WithProperty(name: "ServerVersion", value: VersionInformation.Version)
            .Enrich.WithProperty(name: "ProcessName", value: VersionInformation.Product)
            .WriteToDebuggerAwareOutput()
            .CreateLogger();
    }

    private static LoggerConfiguration WriteToDebuggerAwareOutput(this LoggerConfiguration configuration)
    {
        LoggerSinkConfiguration writeTo = configuration.WriteTo;

        return Debugger.IsAttached ? writeTo.Debug() : writeTo.Console();
    }

    private static void SetH1ListenOptions(ListenOptions listenOptions)
    {
        listenOptions.Protocols = HttpProtocols.Http1;
    }

    private static void SetH2ListenOptions(ListenOptions listenOptions)
    {
        listenOptions.Protocols = HttpProtocols.Http2;
    }

    [SuppressMessage(
        category: "Microsoft.Reliability",
        checkId: "CA2000:DisposeObjectsBeforeLosingScope",
        Justification = "Lives for program lifetime"
    )]
    [SuppressMessage(
        category: "SmartAnalyzers.CSharpExtensions.Annotations",
        checkId: "CSE007:DisposeObjectsBeforeLosingScope",
        Justification = "Lives for program lifetime"
    )]
    private static void SetHttpsListenOptions(ListenOptions listenOptions, string certFile)
    {
        listenOptions.Protocols = HttpProtocols.Http1AndHttp2AndHttp3;
        X509Certificate2 cert = X509CertificateLoader.LoadPkcs12FromFile(
            certFile,
            password: null,
            keyStorageFlags: X509KeyStorageFlags.EphemeralKeySet
        );
        listenOptions.UseHttps(cert);
    }

    private static void SetKestrelOptions(
        KestrelServerOptions options,
        int httpPort,
        int httpsPort,
        int h2Port,
        string configurationFilesPath
    )
    {
        options.DisableStringReuse = false;
        options.AllowSynchronousIO = false;
        options.AddServerHeader = false;
        options.Limits.MinResponseDataRate = null;
        options.Limits.MinRequestBodyDataRate = null;

        string certFile = Path.Combine(path1: configurationFilesPath, path2: "server.pfx");

        if (httpsPort != 0 && File.Exists(certFile))
        {
            Console.WriteLine($"Listening on HTTPS port: {httpsPort}");
            options.Listen(address: IPAddress.Any, port: httpsPort, configure: o =>
                SetHttpsListenOptions(listenOptions: o, certFile: certFile)
            );
        }

        if (h2Port != 0)
        {
            Console.WriteLine($"Listening on H2 port: {h2Port}");
            options.Listen(address: IPAddress.Any, port: h2Port, configure: SetH2ListenOptions);
        }

        Console.WriteLine($"Listening on HTTP port: {httpPort}");
        options.Listen(address: IPAddress.Any, port: httpPort, configure: SetH1ListenOptions);
    }
}
