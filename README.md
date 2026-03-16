# Webhook Inspector

A developer tool for capturing and replaying webhooks. Point any webhook sender at a generated URL, inspect the request in real time, and replay it to any target.

---

## Features

- **Capture** — generates a unique `/hook/<id>` URL that accepts any HTTP method. All incoming requests are stored with their method, headers, body, path, and query string.
- **Inspect** — view the full captured request including pretty-printed headers and body.
- **Replay** — resend a captured request to any target URL with a 10-second timeout. Displays the response status code and body.
- **Live updates** — the endpoint page updates in real time via SignalR when new events arrive. No manual refresh needed.
- **Pin** — pin important events and endpoints to prevent accidental deletion.
- **Swagger UI** — all API routes are documented at `/swagger`.

---

## Tech stack

|           |                                             |
| --------- | ------------------------------------------- |
| Framework | ASP.NET Core 8 — Minimal APIs + Razor Pages |
| Database  | SQLite via Entity Framework Core 8          |
| Real-time | SignalR                                     |
| Frontend  | Vanilla JS, server-rendered Razor Pages     |
| Tests     | xUnit, Moq, in-memory SQLite                |

---

## Getting started

### 1. Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- EF Core CLI tools (if not already installed):

```bash
dotnet tool install -g dotnet-ef
```

### 2. Clone and run

```bash
git clone https://github.com/Pattuu/webhook-inspector.git
cd WebhookInspector

dotnet ef database update --project WebhookInspector
dotnet run --project WebhookInspector
```

Open [http://localhost:5129](http://localhost:5129). The app is ready to use with no further configuration.

> **Swagger UI** is available at [http://localhost:5129/swagger](http://localhost:5129/swagger).

### 3. Run the tests

```bash
dotnet test
```

---

## Optional: Receive webhooks from external services

By default the app only accepts requests from your local machine. To receive webhooks from external services, use [ngrok](https://ngrok.com) to open a public tunnel. No server or deployment needed.

**One-time ngrok setup:**

1. Create a free account at [ngrok.com](https://ngrok.com) and install the agent
   - [direct download](https://ngrok.com/download)
2. Add your auth token (copy it from the ngrok dashboard under _Your Authtoken_):
   ```bash
   ngrok config add-authtoken YOUR_TOKEN
   ```
3. Claim your free static domain at [dashboard.ngrok.com/domains](https://dashboard.ngrok.com/domains). This gives you a permanent URL that does not change between restarts

**Each time you want a public URL:**

Open a second terminal alongside the running app and run:

```bash
ngrok http --domain=your-slug.ngrok-free.app 5129
```

The dashboard automatically detects the tunnel and shows your public URL in a banner. When you create a new endpoint, the shareable public hook URL appears alongside the local one.

> Without ngrok the tool works exactly the same for local use, for example testing between services on the same machine, manual requests via curl or Postman, etc.

---

## Optional: Password protection

By default the app is open to anyone who can reach it. If you are using ngrok, you should enable a password so that only you can view the dashboard and captured data.

The password is stored using [.NET User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets). It keeps sensitive values off disk and out of git entirely.

**Enable password protection:**

```bash
dotnet user-secrets init --project WebhookInspector
dotnet user-secrets set "Auth:Password" "your-chosen-password" --project WebhookInspector
```

Restart the app. You will be prompted for the password on first visit. A _Sign out_ button appears in the dashboard header. The session lasts 7 days before you need to sign in again.

**Remove password protection:**

```bash
dotnet user-secrets remove "Auth:Password" --project WebhookInspector
```

Restart the app. The password prompt is gone and the app is fully open again.

> **What stays public even with auth enabled:** The `/hook/<id>` capture endpoints are intentionally unauthenticated. External services must be able to POST to them without credentials. Everything else (the dashboard, event viewer, and all API routes) requires the session cookie obtained after signing in.

---

## Usage

1. **Create an endpoint** — enter an optional name and click _Create new endpoint_. You get a unique URL like `http://localhost:5129/hook/a3f92b1c`.
2. **Send a webhook** — point any webhook sender at that URL, or just open it in a browser. The request is captured immediately and appears in the events table.
3. **Inspect** — click an event to see the full request: method, path, query string, headers, and body.
4. **Replay** — enter a target URL in the replay form and click _Replay_. The original request is reconstructed and sent. The response status code and body are shown inline.
5. **Pin** — pin events or endpoints you want to keep. Pinned items are protected from bulk deletion. Pinning an event automatically pins its parent endpoint.

---

## Project structure

```
WebhookInspector/
├── Data/
│   └── AppDbContext.cs          # EF Core context, schema configuration
├── Hubs/
│   └── WebhookHub.cs            # SignalR hub for live event notifications
├── Migrations/                  # EF Core migration history
├── Models/                      # Entity and DTO classes
├── Pages/
│   ├── Index                    # Dashboard — list and create endpoints
│   ├── Login                    # Password sign-in page
│   ├── Endpoints/View           # Endpoint detail + live event table
│   └── Events/View              # Event detail + replay form
├── Services/
│   ├── EndpointService.cs       # Endpoint CRD and pin logic
│   ├── EventService.cs          # Capture, replay, and event management
│   └── NgrokService.cs          # Detects active ngrok tunnel for public URL display
└── Program.cs                   # DI wiring, auth configuration, and Minimal API routes

WebhookInspector.Tests/
├── Helpers/
│   ├── TestDb.cs                # Real in-memory SQLite per test
│   └── FakeHttpMessageHandler.cs
├── EndpointServiceTests.cs      # 45 tests
├── EventServiceTests.cs         # 64 tests
└── NgrokServiceTests.cs         # 7 tests
```

---

## Architecture

Business logic lives entirely in `EndpointService` and `EventService`. Razor PageModels are thin, they call services and pass results to the view. `Program.cs` is wiring only, minimal API handlers delegate directly to services without any inline logic.

The capture flow:

1. External service sends a request to `/hook/<id>`
2. `EventService.CaptureAsync` reads the body, headers, method, path, and query string and writes a `CapturedEvent` to SQLite
3. SignalR notifies any connected browser viewing that endpoint, which fetches the updated event table

The replay flow:

1. User submits a target URL on the event detail page
2. `EventService.ReplayToUrlAsync` reconstructs an `HttpRequestMessage` from the stored data, filters problematic headers (`Host`, `Content-Length`), and sends it with a 10-second timeout
3. The response status code and body (truncated at 4000 characters) are returned and displayed inline

The auth flow:

1. All Razor Pages require a session cookie (`AuthorizeFolder("/")` convention in `Program.cs`)
2. All API routes require the same cookie (`.RequireAuthorization()` on each route)
3. `/hook/<id>` capture routes and `/health` are explicitly left open
4. If `Auth:Password` is empty (default), the Login page signs the user in automatically with no visible prompt
5. If `Auth:Password` is set via User Secrets, the Login page shows a password form
