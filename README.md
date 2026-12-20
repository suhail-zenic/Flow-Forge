<div align="center">

<img src="frontend/public/favicon.svg" width="72" alt="FlowForge logo" />

# FlowForge

**A visual workflow automation builder.**
Drag triggers, API calls and logic onto a canvas, wire them together, and watch every step execute live.

[![CI](https://github.com/suhail-zenic/Flow-Forge/actions/workflows/ci.yml/badge.svg)](https://github.com/suhail-zenic/Flow-Forge/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-5.9-3178C6?logo=typescript&logoColor=white)
![SignalR](https://img.shields.io/badge/realtime-SignalR-7B42BC)
![License: MIT](https://img.shields.io/badge/license-MIT-green)

[![Deploy to Render](https://render.com/images/deploy-to-render-button.svg)](https://render.com/deploy?repo=https://github.com/suhail-zenic/Flow-Forge)

</div>

![FlowForge editor showing a live run trace](docs/editor-run-trace.png)

## What it does

FlowForge is a self-hosted automation platform in the spirit of Zapier or n8n, built from scratch. A workflow is a graph of **nodes**: a trigger starts it, then actions and logic run in order and pass data to each other through `{{ template }}` expressions.

- **Visual editor:** drag nodes from the palette, connect handles, configure everything in a side panel. Validation problems show up as you edit.
- **Three trigger types:** run it by hand with a JSON payload, call its **webhook** URL, or put it on a **cron schedule**.
- **Real integrations:** call any REST API, send Slack, Discord or Teams messages, send email over SMTP, branch with if/else, reshape data, add delays.
- **Live execution tracing:** runs execute in the background, and the server streams every step over **SignalR**. The canvas lights up the path the run took; skipped branches fade out; each step shows its logs, output JSON and timing.
- **Dashboard:** KPIs, a 14-day activity chart and a live feed of runs across all workflows.

<table>
  <tr>
    <td><img src="docs/dashboard.png" alt="Dashboard" /></td>
    <td><img src="docs/editor.png" alt="Editor" /></td>
  </tr>
</table>

## Architecture

```mermaid
flowchart LR
  subgraph Browser["React 19 + TypeScript (Vite)"]
    Editor["Canvas editor<br/>(React Flow)"]
    Dash["Dashboard"]
  end

  subgraph API["ASP.NET Core 10"]
    REST["Minimal API<br/>endpoints"]
    Hub["SignalR hub"]
    Queue[["Channel-based<br/>execution queue"]]
    Worker["ExecutionWorker<br/>(4 parallel runs)"]
    Sched["ScheduleWorker<br/>(cron)"]
    Engine["WorkflowEngine<br/>+ node plugins"]
  end

  DB[(SQLite<br/>EF Core)]
  Ext(("External APIs,<br/>Slack, SMTP"))

  Editor -- "save / run" --> REST
  Webhook(("Webhook<br/>caller")) --> REST
  REST -- enqueue --> Queue
  Sched -- enqueue --> Queue
  Queue --> Worker --> Engine
  Engine --> Ext
  Worker -- "step events" --> Hub
  Hub -. "live updates" .-> Editor & Dash
  REST & Worker <--> DB
```

The backend follows a **clean, layered structure**:

| Project | Responsibility |
| --- | --- |
| `FlowForge.Core` | Domain model, graph engine, template language, validator and the built-in node plugins. No dependency on ASP.NET or EF. |
| `FlowForge.Infrastructure` | EF Core `DbContext` (SQLite), JSON column mapping, seed data. |
| `FlowForge.Api` | Minimal API endpoints, SignalR hub, background workers, rate limiting, OpenAPI. |
| `FlowForge.Tests` | xUnit unit tests for the engine plus end-to-end API tests with `WebApplicationFactory`. |

## Engineering highlights

**Branch-aware graph execution.** The engine walks the graph in topological order and gives every edge a decision: *active* or *inactive*. A node runs when all its incoming edges are decided and at least one is active; otherwise it is skipped and its outgoing edges become inactive too. With this one rule, if/else branches can split and join again later, and the join node runs exactly once, with no special cases ([`WorkflowEngine.cs`](backend/src/FlowForge.Core/Engine/WorkflowEngine.cs)).

**Self-describing plugin nodes.** Each node type is one class that implements `INodeExecutor` and returns a `NodeDescriptor` (fields, types, defaults, output ports). The React palette and configuration forms are generated from `/api/nodes`, so adding a node never touches the frontend.

**A safe template language.** `{{ http_1.body.items[0].name }}`, `{{ items.length }}`, `{{ $now }}`: path resolution over JSON with no code execution. JSON templates keep their types: `"{{ http_1.body }}"` gives the object itself, not a string.

**Durable background execution.** API calls only *enqueue* runs (`202 Accepted`). A `BackgroundService` drains a `System.Threading.Channels` queue with bounded parallelism. Every run is persisted before it's queued, so after a crash or restart interrupted runs are marked failed and queued ones are picked up again.

**Real-time without polling.** Step events are saved, then pushed through a strongly-typed SignalR hub. Clients subscribe per workflow (groups), and the dashboard gets execution-level events. The UI merges live events with REST snapshots so a stale response never overwrites a newer state.

**Production touches.** Per-workflow rate limiting on public webhooks, validation (cycle detection, a single trigger, required fields, unreachable nodes), RFC 7807 problem details, health checks, OpenAPI docs with Scalar, SQLite WAL mode, UTC-safe timestamps, `TreatWarningsAsErrors`, and a multi-stage Docker image that serves the API and UI from one container.

## Built-in nodes

| Category | Node | What it does |
| --- | --- | --- |
| Trigger | **Manual Trigger** | Run from the editor with a JSON payload |
| Trigger | **Webhook** | `POST /api/hooks/{id}`; the JSON body becomes `{{ trigger }}` |
| Trigger | **Schedule** | Cron expression (UTC) |
| Action | **HTTP Request** | Any method, headers and body; parses JSON responses |
| Action | **Set Data** | Build a new JSON object from earlier outputs |
| Action | **Chat Message** | Slack, Discord or Microsoft Teams incoming webhooks |
| Action | **Send Email** | SMTP, with a simulation mode when unconfigured |
| Action | **Log** | Write to the execution log |
| Logic | **If / Else** | Compare values (numeric-aware) and route to `true` / `false` |
| Logic | **Delay** | Pause for up to 5 minutes |

## Getting started

### Option 1: Docker (one command)

```bash
docker compose up --build
```

Open **http://localhost:8080**. Data is kept in a Docker volume.

### Option 2: deploy to Render

Click **Deploy to Render** above (or *New → Blueprint* in Render and pick this repo). [`render.yaml`](render.yaml) builds the Docker image and runs it on the free plan with a `/health` check. Free instances sleep after 15 minutes idle (the first request takes about 50 s to wake one), and the SQLite data resets on each deploy, after which the example workflows are re-seeded.

### Option 3: run locally for development

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 22+](https://nodejs.org).

```bash
# Terminal 1: API on http://localhost:5080
cd backend/src/FlowForge.Api
dotnet run

# Terminal 2: UI on http://localhost:5173 (proxies /api and /hubs to the API)
cd frontend
npm install
npm run dev
```

The database is created automatically and seeded with three example workflows:

- **Order Router:** if/else branching that joins again, simulated email, templates.
- **GitHub Repo Pulse:** a scheduled call to the live GitHub API, summarised.
- **Incident Alert:** a webhook-triggered alert that pages on-call only for critical incidents.

### Try the webhook

Activate **Incident Alert** in the editor, then:

```bash
curl -X POST http://localhost:5080/api/hooks/<workflow-id> \
  -H "Content-Type: application/json" \
  -d '{"severity":"critical","service":"payments-api","message":"Health check failing"}'
```

The run appears on the dashboard and the canvas in real time.

### Run the tests

```bash
cd backend
dotnet test
```

## API

Interactive docs are at **`/scalar/v1`** (the OpenAPI document is at `/openapi/v1.json`).

| Method | Route | Description |
| --- | --- | --- |
| `GET` | `/api/nodes` | Node catalog (drives the editor UI) |
| `GET` `POST` | `/api/workflows` | List / create workflows |
| `GET` `PUT` `DELETE` | `/api/workflows/{id}` | Read / replace / delete |
| `POST` | `/api/workflows/{id}/duplicate` | Copy a workflow |
| `POST` | `/api/workflows/validate` | Validate a graph without saving |
| `POST` | `/api/workflows/{id}/run` | Queue a manual run → `202` + execution id |
| `GET` | `/api/workflows/{id}/executions` | Run history |
| `GET` | `/api/executions/{id}` | A run with every step's output and logs |
| `POST` | `/api/hooks/{id}` | Public webhook trigger (rate limited) |
| `GET` | `/api/stats` | Dashboard metrics |
| `WS` | `/hubs/executions` | SignalR: `ExecutionUpdated`, `StepUpdated` |

## Configuration

| Setting | Default | Purpose |
| --- | --- | --- |
| `ConnectionStrings__FlowForge` | `Data Source=flowforge.db` | SQLite database path |
| `Smtp__Host` / `Port` / `Username` / `Password` / `From` | *(empty)* | Real email delivery for the Send Email node |

## Project structure

```
flowforge/
├── backend/
│   ├── src/
│   │   ├── FlowForge.Core/            # engine, templates, validator, nodes
│   │   ├── FlowForge.Infrastructure/  # EF Core + SQLite
│   │   └── FlowForge.Api/             # endpoints, SignalR, background workers
│   └── tests/FlowForge.Tests/         # unit + integration tests
├── frontend/
│   └── src/
│       ├── api/        # typed REST client + SignalR hooks
│       ├── editor/     # canvas node, palette, inspector, run trace
│       └── pages/      # Dashboard, Editor
├── Dockerfile          # multi-stage: Node → .NET SDK → ASP.NET runtime
└── docker-compose.yml
```

## Roadmap

- Authentication and multi-user workspaces
- Encrypted credential store for API keys
- Loop / "for each" node and sub-workflows
- Retry policies with exponential backoff per node
- PostgreSQL provider and horizontal scaling with a Redis backplane for SignalR

## License

[MIT](LICENSE)
