# StockAdvisor

An AI stock-move analyst in C#/.NET 10 on Azure Functions. Every morning it checks your watch list, and when a stock moves past your threshold, an AI agent built with **Microsoft Agent Framework** and **Azure OpenAI** investigates why, then emails you a short, grounded explanation.

## What it does

1. **Checks prices.** Each ticker's latest price is compared with its rolling average over the last `BaselineDays` trading days (7 by default).
2. **Picks the movers.** A ticker is investigated only when its move, up or down, meets at least one subscriber's `ThresholdPercent`.
3. **Investigates with an agent.** The analyst agent gets only the price move and decides what to look up using tools (below). It writes 2 to 4 sentences on the likely drivers, says whether the move looks stock-specific or market-wide, notes any premium or discount to a model fair value, and ends with `Confidence: low|medium|high`.
4. **Emails a digest.** Each subscriber gets one email with their movers, the agent's analysis, the headlines and the fair value. No movers, no email.

It runs on a timer at 9:00 every day (`0 0 9 * * *`, in the `WEBSITE_TIME_ZONE` time zone, Pacific by default), and on demand from an HTTP endpoint.

## The agent

The analyst is a Microsoft Agent Framework `AIAgent` over Azure OpenAI. Its instructions are in [Program.cs](StockAlertAgent.Functions/Program.cs); it is run by [AgentAnalysisService.cs](StockAlertAgent.Functions/Services/AgentAnalysisService.cs).

**Tools** ([StockResearchTools.cs](StockAlertAgent.Functions/Services/StockResearchTools.cs)). Plain C# methods turned into tools with `AIFunctionFactory.Create`. Their `[Description]` attributes tell the model what each one does, the model asks for the calls it wants, and Agent Framework runs them and passes the results back until the model writes its answer:

| Tool | What it returns |
|---|---|
| `get_price_move` | Any ticker's move against its rolling average. The agent uses it on SPY, QQQ, a sector ETF or a peer to tell a stock-specific move from a market-wide one |
| `get_recent_headlines` | Recent news headlines for a ticker (Google News RSS) |
| `get_fair_value` | A model intrinsic value from Financial Modeling Prep's discounted cash flow model |

**Guardrails**

- A budget of 8 tool calls per analysis keeps cost and time bounded.
- Ticker symbols are validated before any tool runs.
- Every tool call is logged.
- The instructions ground the answer: use only what the tools returned, invent nothing, and give no buy or sell advice.
- If the agent fails, the email still goes out with a plain description of the move, the headlines and the fair value.

A typical run on a tech stock: the agent checks QQQ, finds the whole sector moved, reads the stock's headlines and fair value, and reports that the move looks market-wide.

## Architecture

| Part | Where | What it does |
|---|---|---|
| Timer and HTTP triggers | `Functions/` | `DailyStockAlertFunction` (daily) and `RunNowFunction` (`GET` or `POST /api/run-now`, function key) |
| Orchestrator | `Services/StockAlertOrchestrator.cs` | Fetches every unique ticker once, analyzes each mover once, and fans out one digest per subscriber with that subscriber's own threshold |
| Prices | `Services/FailoverPriceService.cs` | Yahoo Finance first, Tiingo if Yahoo fails |
| News | `Services/GoogleNewsService.cs` | Google News RSS search |
| Fair value | `Services/FmpFairValueService.cs` | Financial Modeling Prep DCF |
| Analysis | `Services/AgentAnalysisService.cs`, `StockResearchTools.cs` | The agent and its tools |
| Email | `Services/GmailEmailService.cs` | Gmail SMTP through MailKit |

Settings are bound to typed options classes in `Models/`. The orchestrator depends only on the interfaces in `Abstractions/` (prices, news, fair value, analysis, email, settings), and everything is wired up in [Program.cs](StockAlertAgent.Functions/Program.cs).

## Tech stack

.NET 10, Azure Functions v4 (isolated worker), Microsoft Agent Framework (`Microsoft.Agents.AI.OpenAI`), Azure OpenAI (gpt-5.4-mini) through its OpenAI-compatible v1 API with the official `OpenAI` SDK, MailKit, Application Insights.

## Run it locally

Needs the .NET 10 SDK, [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) 4, and the Azure CLI signed in.

1. **Create your settings file.** Copy [local.settings.example.json](StockAlertAgent.Functions/local.settings.example.json) to `StockAlertAgent.Functions/local.settings.json`, then add your subscribers and tickers, a Gmail app password, and Tiingo and FMP API keys. `local.settings.json` is ignored by git; never commit it.

   ```powershell
   Copy-Item StockAlertAgent.Functions/local.settings.example.json StockAlertAgent.Functions/local.settings.json
   ```

2. **Create the Azure OpenAI resources.** [infra/setup-azure-openai.ps1](infra/setup-azure-openai.ps1) creates the resource group, the Azure OpenAI resource and a gpt-5.4-mini deployment, then writes the endpoint, key and deployment name into `local.settings.json` (saving a `.bak` backup first). It is billed per token. To remove everything: `az group delete --name rg-stockadvisor`.

   ```powershell
   ./infra/setup-azure-openai.ps1
   ```

3. **Start it and trigger a run.**

   ```powershell
   cd StockAlertAgent.Functions
   func start
   Invoke-WebRequest http://localhost:7071/api/run-now
   ```

## Not investment advice

The analysis is generated by an AI model from public headlines and a model fair value. It explains possible reasons for a move; it is not a recommendation to buy or sell anything.
