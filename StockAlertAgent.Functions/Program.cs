using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;
using StockAlertAgent.Functions.Services;

var builder = FunctionsApplication.CreateBuilder(args);

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

builder.Services
    .AddOptions<StockAlertOptions>()
    .Bind(builder.Configuration.GetSection(StockAlertOptions.SectionName))
    .ValidateOnStart();

builder.Services.AddSingleton<IValidateOptions<StockAlertOptions>, StockAlertOptionsValidator>();

builder.Services
    .AddOptions<GmailOptions>()
    .Bind(builder.Configuration.GetSection(GmailOptions.SectionName));

builder.Services
    .AddOptions<GithubModelsOptions>()
    .Bind(builder.Configuration.GetSection(GithubModelsOptions.SectionName));

builder.Services
    .AddOptions<TiingoOptions>()
    .Bind(builder.Configuration.GetSection(TiingoOptions.SectionName));

builder.Services
    .AddOptions<FmpOptions>()
    .Bind(builder.Configuration.GetSection(FmpOptions.SectionName));

builder.Services.AddHttpClient<GoogleNewsService>(c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 StockAlertAgent/1.0");
});

builder.Services.AddHttpClient("yahoo", c =>
{
    c.BaseAddress = new Uri("https://query1.finance.yahoo.com/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 StockAlertAgent/1.0");
});

builder.Services.AddHttpClient("tiingo", (sp, c) =>
{
    var opts = sp.GetRequiredService<IOptions<TiingoOptions>>().Value;
    c.BaseAddress = new Uri(opts.BaseUrl);
    if (!string.IsNullOrWhiteSpace(opts.ApiKey))
        c.DefaultRequestHeaders.Add("Authorization", $"Token {opts.ApiKey}");
});

builder.Services.AddHttpClient("fmp", (sp, c) =>
{
    var opts = sp.GetRequiredService<IOptions<FmpOptions>>().Value;
    c.BaseAddress = new Uri(opts.BaseUrl);
});

builder.Services.AddSingleton<ISettingsRepository, ConfigSettingsRepository>();
builder.Services.AddSingleton<YahooPriceService>();
builder.Services.AddSingleton<TiingoPriceService>();
builder.Services.AddSingleton<IPriceService, FailoverPriceService>();
builder.Services.AddSingleton<INewsService, GoogleNewsService>();
builder.Services.AddSingleton<IFairValueService, FmpFairValueService>();
builder.Services.AddSingleton<IAnalysisService, AgentAnalysisService>();
builder.Services.AddSingleton<IEmailService, GmailEmailService>();
builder.Services.AddSingleton<IStockAlertOrchestrator, StockAlertOrchestrator>();

builder.Services.AddSingleton<AIAgent>(sp =>
{
    var opts = sp.GetRequiredService<IOptions<GithubModelsOptions>>().Value;

    var openAiClient = new OpenAIClient(
        new ApiKeyCredential(opts.Token),
        new OpenAIClientOptions { Endpoint = new Uri(opts.Endpoint) });

    return openAiClient
        .GetChatClient(opts.ModelId)
        .AsAIAgent(
            instructions:
                "You are a concise stock analyst. Given a ticker's recent price move, recent " +
                "headlines, and (when provided) a model intrinsic fair value, explain in 2-4 " +
                "sentences plausible drivers of the move using only the provided context. If a " +
                "fair value is given, briefly note whether the current price sits at a premium " +
                "or discount to that intrinsic value -- treat this as model output, not a " +
                "recommendation, and do not conflate it with analyst price targets. Do not " +
                "invent facts. End with 'Confidence: low|medium|high' based on how directly " +
                "the headlines explain the move.",
            name: "StockMoveAnalyst");
});

builder.Build().Run();
