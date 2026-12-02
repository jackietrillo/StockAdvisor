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
    .AddOptions<AzureOpenAIOptions>()
    .Bind(builder.Configuration.GetSection(AzureOpenAIOptions.SectionName));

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
    var opts = sp.GetRequiredService<IOptions<AzureOpenAIOptions>>().Value;

    // Azure OpenAI's v1 API is OpenAI-compatible: the OpenAI SDK pointed at
    // {endpoint}/openai/v1/ with the resource key, using the deployment name as the model.
    var openAiClient = new OpenAIClient(
        new ApiKeyCredential(opts.ApiKey),
        new OpenAIClientOptions { Endpoint = opts.V1Endpoint });

    return openAiClient
        .GetChatClient(opts.Deployment)
        .AsAIAgent(
            instructions:
                "You are a concise stock analyst. You are given a ticker whose price just moved " +
                "past an alert threshold. Use your tools to investigate before answering: " +
                "1) call get_price_move on a broad market ETF (SPY, or QQQ for tech) to see whether " +
                "the move is market-wide; for a clearer picture you may also check a sector ETF or " +
                "a close peer. 2) call get_recent_headlines for the ticker to find company-specific " +
                "drivers. 3) call get_fair_value for the ticker. Keep tool use focused; you have a " +
                "small budget of calls. " +
                "Then, in 2-4 sentences, explain the plausible drivers of the move using only what " +
                "the tools returned, and say whether it looks stock-specific or market-wide. If a " +
                "fair value was available, briefly note whether the price sits at a premium or " +
                "discount to it -- this is model output, not a recommendation or an analyst price " +
                "target. Do not invent facts or give buy/sell advice. End with " +
                "'Confidence: low|medium|high' based on how directly the evidence explains the move.",
            name: "StockMoveAnalyst");
});

builder.Build().Run();
