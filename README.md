# AI Agent Alerts with SignalR: Angular 22 + ASP.NET Core

Source code for part 5 of the Core Knowledge Sharing .NET + AI series. In part 4 an AI agent (Claude Code, over MCP)
proposed a price change, and an admin approved it on an Angular 22 page, after pressing **Refresh**. Now it is live, in
both directions:

1. Claude Code proposes a price change over MCP.
2. The admin page shows it **by itself**, through **SignalR**. There is no Refresh button any more.
3. Claude waits for the decision with a new tool, `wait_for_review`, which runs as an **MCP task**: the call returns at
   once, and Claude keeps working.
4. The admin clicks Approve.
5. The task completes, and Claude gets a new turn by itself and reports the decision.

**Watch the video (part 5):** link added here when it goes live

Part 4 (the Angular admin page): https://youtu.be/fDm_Cxt9TkI · code: https://github.com/ankush1802/angular-jwt-aspnetcore-admin ·
Part 3 (AI suggests, human approves): https://youtu.be/zsiTWsZLAJg · Part 2 (JWT): https://youtu.be/3Fy5U50Rxbg ·
Part 1 (the MCP server): https://youtu.be/UZC43eK3KZ8

## What changed since part 4

**API (`ProductsApi/`)**

| File | What |
|---|---|
| `Approvals/ChangeRequestHub.cs` | the SignalR hub, `[Authorize(Roles = "Admin")]`, and `IAdminClient` (the messages: `RequestFiled`, `RequestReviewed`) |
| `Approvals/ChangeRequestEvents.cs` | one singleton that tells everyone: the admin pages (`IHubContext`) and any AI that waits (`TaskCompletionSource`) |
| `Approvals/ChangeRequestService.cs` | calls `Filed` after a request is saved (AI over MCP, or a person over REST) |
| `Controllers/ChangeRequestsController.cs` | calls `Reviewed` after an approval is committed, and after a rejection (a stale 409 tells nobody) |
| `Tools/ChangeRequestTools.cs` | the new MCP tool `wait_for_review`: listens first, then reads the database; only your own requests; 30-minute limit |
| `Program.cs` | the JWT from the `access_token` query string for `/hubs` paths, `AddSignalR()`, `MapHub(...)` with `CloseOnAuthenticationExpiration = true`, and `.WithTasks(...)` for `wait_for_review` only |
| `ProductsApi.csproj` | `ModelContextProtocol.Extensions.Tasks` 2.4.1 (matches `ModelContextProtocol.AspNetCore` 2.4.1) |

**Angular (`admin-ui/`)**

| File | What |
|---|---|
| `src/app/approvals/approvals.ts` | one `HubConnectionBuilder` connection: `accessTokenFactory`, `withCredentials: false`, `withAutomaticReconnect()`, the handlers, a `live` signal |
| `src/app/approvals/approvals.html` | a Live / Offline badge instead of the Refresh button, the alert, the new row flashes |
| `src/app/auth/auth.ts` | `validToken()`: the access token, refreshed first when less than 30 seconds are left |
| `src/styles.css` | the badge, the alert and the flash |
| `package.json` | `@microsoft/signalr` 11.0.0 |

## Run it

Requirements: .NET 10 SDK, PostgreSQL, Node.js 22.22.3+ or 24.15+ (what Angular 22 needs), and for the AI part Claude Code
2.1.304 or later (MCP tasks).

```bash
git clone https://github.com/ankush1802/signalr-angular-aspnetcore-ai-alerts.git
cd signalr-angular-aspnetcore-ai-alerts/ProductsApi
```

1. Secrets go in user secrets, never in `appsettings.json`:
   ```bash
   dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)"
   dotnet user-secrets set "Seed:AdminPassword" "<an admin password>"
   ```
2. Pass your real database password through an environment variable (`appsettings.json` only has a placeholder):
   ```bash
   export ConnectionStrings__Default="Host=localhost;Port=5432;Database=productsalertsdb;Username=postgres;Password=<your password>"
   ```
3. `dotnet run`. The API listens on `http://localhost:5080`, the hub on `/hubs/change-requests`. The database is created on
   first start with the products, the roles and `admin@demo.local` (`EnsureCreated`, demo only).
4. In a second terminal:
   ```bash
   cd admin-ui
   npm install
   npm start
   ```
   Open `http://localhost:4300` and sign in as `admin@demo.local`. The badge says **Live**.

Port 4200 was taken on the machine used for the video, so the dev server runs on **4300**. If you change it, change the
CORS origin in `ProductsApi/Program.cs` too.

## Is the hub locked?

The first call of every SignalR connection is negotiate:

```bash
curl -si -X POST "localhost:5080/hubs/change-requests/negotiate?negotiateVersion=1" | head -1
# HTTP/1.1 401 Unauthorized             (no token)
curl -si -X POST "localhost:5080/hubs/change-requests/negotiate?negotiateVersion=1" -H "Authorization: Bearer $TOKEN" | head -1
# HTTP/1.1 403 Forbidden                (the AI's account: a User, not an Admin)
curl -s -X POST "localhost:5080/hubs/change-requests/negotiate?negotiateVersion=1" -H "Authorization: Bearer $ADMIN_TOKEN"
# {"negotiateVersion":1,"connectionId":"...","availableTransports":[{"transport":"WebSockets",...
```

## Try the whole loop

1. Register the AI's account (a normal **User**) and give Claude Code its token, as in part 3:
   ```bash
   pick() { grep -o "\"$1\":\"[^\"]*" | cut -d'"' -f4; }
   AI_USER="{\"email\":\"claude@demo.local\",\"password\":\"$AI_PASSWORD\"}"
   curl -s localhost:5080/api/auth/register --json "$AI_USER" > /dev/null
   export PRODUCTS_API_TOKEN=$(curl -s localhost:5080/api/auth/login --json "$AI_USER" | pick accessToken)
   claude --tools ""
   ```
   `.mcp.json` in `ProductsApi/` points Claude Code at `http://localhost:5080/mcp` with `Bearer ${PRODUCTS_API_TOKEN}`.
2. Keep the admin page open next to it, and ask:
   *"The Webcam 1080p (product 7) should go down to 2299 to match a competitor. Propose that price change, then wait for
   the admin's decision and tell me what happened."*
3. Claude Code shows the confirm dialog (part 3). Accept: the request is filed, and the page shows the alert at once.
4. Claude calls `wait_for_review`. It becomes an MCP task: Claude's turn ends, and the footer shows **1 MCP task**.
5. Click **Approve** on the page. A moment later Claude speaks again by itself, for example:
   *"The admin (admin@demo.local) approved request #1, and the Webcam 1080p (product 7) now costs 2299.00, down from
   2499.00."*

Interactive Claude Code runs the task in the background. A one-shot `claude -p` run does not use MCP tasks: there the
same call simply waits until the decision.

## Watch the token expire

`AccessTokenMinutes` is 15 in `appsettings.json`. For a quick test, run the API with a 1-minute token:

```bash
Jwt__AccessTokenMinutes=1 dotnet run
```

Sign in and watch the badge. When the minute is up, the server closes the connection (`CloseOnAuthenticationExpiration`),
the client reconnects, `accessTokenFactory` asks `validToken()`, part 4's refresh gets a new token, and the badge is Live
again. In the video's take: Offline at 11:59:00.142, Live at 11:59:00.192.

Without `CloseOnAuthenticationExpiration`, a WebSocket keeps working after its token has expired: the token is only checked
when the connection starts.

## Demo vs production

- The **task store is in memory** (`InMemoryMcpTaskStore`): one server, and a restart forgets the tasks. A real app keeps
  them in a database. Any caller who knows a task id can read that task; ids are random and `/mcp` needs a JWT.
- The **token travels in the URL** for the WebSocket (`?access_token=`). Keep URLs out of your logs.
- **.NET 11** can refresh the token on a live connection (`EnableAuthenticationRefresh`). This code is on .NET 10 (LTS), so it
  closes and reconnects.
- `withCredentials: false`: the page sends a token, not cookies, so the CORS policy needs no `AllowCredentials`. With the
  SignalR default (`true`) the browser blocks the negotiate call.
- Everything from part 4 still applies: refresh token in an HttpOnly cookie, environment files, revoke on sign out, HTTPS.

## Versions

Angular 22.3 (CLI 22.3.1), TypeScript 6.0, zoneless · @microsoft/signalr 11.0.0 · .NET 10 ·
ModelContextProtocol.AspNetCore 2.4.1 · ModelContextProtocol.Extensions.Tasks 2.4.1 ·
Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.16 · Microsoft.AspNetCore.Authentication.JwtBearer 10.0.16 ·
Microsoft.Bcl.Cryptography 10.0.16 (pinned) · Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0 · tested with Claude Code 2.1.345

Created by Ankush Agnihotri · ankush1802@outlook.com · YouTube: Core Knowledge Sharing
