using GraphQL.Client.Abstractions;
using GraphQL.Client.Http;
using GraphQL.Client.Serializer.SystemTextJson;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Extensions.Http;
using SS14.ChangelogTool.Clients;
using SS14.ChangelogTool.Commands;
using SS14.ChangelogTool.Options;
using SS14.ChangelogTool.Services;
using System.CommandLine;
using System.Net;
using SS14.ChangelogTool.LocalGit;

namespace SS14.ChangelogTool;

public static class Registry
{
    public static IServiceCollection RegisterDependencies(this IServiceCollection services)
    {
        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        services.AddOptions<ChangelogToolOptions>()
            .Bind(configuration)
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ChangelogToolOptions>, ChangelogToolOptionsValidator>();
        
        services.AddLogging(builder =>
        {
            builder.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "[HH:mm:ss] ";
            });
            builder.SetMinimumLevel(LogLevel.Information);
        });
        services.AddSingleton<IChangelogFileManager, ChangelogFileManager>();
        services.AddSingleton<IPullRequestParserService, ChangelogParserService>();
        services.AddSingleton<IPullRequestService>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<ChangelogToolOptions>>();
            var remoteRepoClient = sp.GetRequiredKeyedService<IRemoteGitRepositoryClient>(opts.Value.PrProvider);
            return new GenericPullRequestService(
                remoteRepoClient, 
                sp.GetRequiredService<ILocalGitRepository>(),
                sp.GetRequiredService<IOptions<ChangelogToolOptions>>(),
                sp.GetRequiredService<ILogger<GenericPullRequestService>>()
            );
        });
        services.AddSingleton<ILocalGitRepository, LocalGitRepository>();
        
        # region Pull Request Clients
        
        services.AddKeyedSingleton<IRemoteGitRepositoryClient, GithubGraphQLClient>("GitHub");
        
        # endregion

        #region clients of different flavours

        // handlers must not be reused
        services.AddTransient<RetryHandler>();

        // Register typed HttpClient for DiscordWebhook with a retry policy
        services.AddHttpClient<DiscordWebhookService>(client => client.Timeout = TimeSpan.FromSeconds(30))
            .AddPolicyHandler(HttpPolicyExtensions.HandleTransientHttpError()
                .OrResult(msg => msg.StatusCode == HttpStatusCode.TooManyRequests)
                .WaitAndRetryAsync(3, retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)))
            );

        services.AddHttpClient<GraphQLHttpClient>((sp, client) =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                var opts = sp.GetRequiredService<IOptions<ChangelogToolOptions>>().Value;
                client.DefaultRequestHeaders.Add("Authorization", $"Bearer {opts.GithubToken}");
            }
        ).AddGitHubRetryHandler();

        services.AddSingleton<IGraphQLClient>(sp =>
        {
            var clientFactory = sp.GetRequiredService<IHttpClientFactory>();
            var client = clientFactory.CreateClient(nameof(GraphQLHttpClient));
            var opts = sp.GetRequiredService<IOptions<ChangelogToolOptions>>();
            var baseUrl = $"{opts.Value.GitHost}/graphql";

            return new GraphQLHttpClient(baseUrl, new SystemTextJsonSerializer(), client);
        });

        #endregion

        services.AddSingleton<ChangelogGeneratorService>();

        services.AddSingleton<Command, UpdateCommand>();
        services.AddSingleton<Command, DumpDiffCommand>();
        services.AddSingleton<Command, SendWebhookCommand>();

        services.AddSingleton<RootCommand>(sp =>
        {
            var rootCommand = new RootCommand("Changelog generator for SS14");
            var commands = sp.GetServices<Command>();
            foreach (var command in commands)
            {
                rootCommand.Subcommands.Add(command);
            }

            return rootCommand;
        });

        return services;
    }

    public static void AddGitHubRetryHandler(this IHttpClientBuilder httpClientBuilder)
    {
        httpClientBuilder.AddHttpMessageHandler<RetryHandler>();
    }
}