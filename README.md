# BidPit

A live auction house. Proxy bidding, anti-snipe extensions, and prices that move
while you watch — built with ASP.NET Core 8, EF Core and jQuery.

**Live demo:** _(set once deployed)_ · **Stack:** ASP.NET Core 8 MVC · EF Core · PostgreSQL · jQuery

---

## What makes this more than a CRUD app

Auctions have a genuinely hard problem at the centre: several people bidding on the
same lot at the same instant, where the wrong answer means someone loses money. Three
things follow from that, and they are what this repository is actually about.

### 1. Bids stay correct under concurrency

Every bid reads the lot, works out the new price, and writes — a textbook read-modify-write
race. The first implementation handled it optimistically: `Auction.Version` is a concurrency
token the `DbContext` bumps on every save, so a bid computed against stale state fails on
write and retries rather than silently overwriting the bid that beat it.

**That was the wrong primary mechanism, and the test proved it.** With fifty writers
spinning on one row, only one wins per round, so the last writer needs O(N) attempts. The
suite failed with thirty-odd bidders exhausting the retry budget and being told to try
again — which, on a real auction in its closing seconds, is exactly when you must not drop
a bid.

So writers now queue instead of spinning. Each bid takes a row-level lock on its auction
for the length of one short transaction:

```csharp
await using var tx = await db.Database.BeginTransactionAsync(ct);
await LockAuctionRowAsync(db, auctionId, ct);   // SELECT 1 ... FOR UPDATE
```

The lock is narrow — one row, one bid, and readers never take it, so the browse page and
the live poll are unaffected. The `Version` token is kept as a backstop rather than
deleted: it still carries correctness on SQLite, which has no row locks, and any write
that somehow reaches `SaveChanges` on stale state. Retries survive too, now with jittered
backoff, but they have become the exception rather than the mechanism.

The proof is [`ConcurrentBiddingTests`](tests/BidPit.Tests/ConcurrentBiddingTests.cs) —
fifty bidders released simultaneously onto one lot against a real PostgreSQL server in a
Testcontainer. SQLite is deliberately not used there: it serialises writers, so it would
pass the test without ever exercising any of this. The assertion that earns its keep is
`BidCount == actual row count`, because `BidCount` is computed from a value read before
the write, and it is the first thing to drift when a lost update slips through.

Writing that test taught me something about the domain, too. My first version asserted
that no bid is ever refused — wrong. Fifty ceilings arriving at once drive the price past
the lower ones while they queue, so a bidder whose maximum is 300 is *correctly* turned
away at a price of 670. For the same reason the highest ceiling does not always win: it
can arrive to find the price already above what the increment rule will let it bid. So
[`BidRejectionReason`](src/BidPit.Infrastructure/Bidding/BidResult.cs) now separates an
honest refusal from `Contention`, which means the system dropped a bid it should have
taken. Only the second is ever allowed to happen.

### 2. Proxy bidding

Bidders submit a *maximum*, not a price. The engine commits the smallest amount that takes
the lead and keeps the rest of the ceiling hidden, raising it automatically when someone
challenges — the same model eBay uses.

| Ada's max | Bo's max | Price settles at | Leader |
|---|---|---|---|
| 200 | — | 100 (the opening price) | Ada |
| 200 | 400 | 205 | Bo |
| 400 | 200 | 205 | Ada |
| 203 | 200 | 203 (capped at Ada's ceiling) | Ada |

Increments are banded by price — a $2 step is meaningful on a $20 lot and noise on a
$2,000 one — in [`BidIncrements`](src/BidPit.Domain/Bidding/BidIncrements.cs).

### 3. Anti-snipe

A bid inside the last 30 seconds pushes the close out by two minutes, so lots are won on
price rather than on network latency. It is four lines of code and it changes the whole
character of the endgame.

---

## It runs itself

The point of the automation is that a reviewer opening the link at 3am sees a working,
moving auction site — not a wall of expired lots and an empty database.

| Worker | What it does |
|---|---|
| [`DatabaseBootstrapper`](src/BidPit.Infrastructure/Automation/DatabaseBootstrapper.cs) | Migrates and seeds before the app takes traffic. A wiped free-tier database comes back demo-ready with no manual step. |
| [`AuctionSettlementService`](src/BidPit.Infrastructure/Automation/AuctionSettlementService.cs) | Closes lots whose time is up, applies the reserve, records the winner. Nothing about ending an auction depends on a user being on the page. |
| [`MarketMakerService`](src/BidPit.Infrastructure/Automation/MarketMakerService.cs) | Places automated bids, weighted toward lots closing soonest. These go through the same `IBidService` as human bids, so the automation exercises the real proxy and concurrency paths. |
| [`AuctionRecyclerService`](src/BidPit.Infrastructure/Automation/AuctionRecyclerService.cs) | Relists settled lots and guarantees something is always in its final minutes. Only ever touches rows flagged `IsDemoData`. |

Bot bidders are labelled `auto_` in the UI and tagged in the bid history rather than
dressed up as real users.

Every worker is individually switchable through `Automation` in configuration, because
integration tests need a still world and production needs a moving one.

### The pipeline runs itself too

- **CI** ([`ci.yml`](.github/workflows/ci.yml)) — build with warnings as errors, `dotnet format --verify-no-changes`, the full test suite including Testcontainers, a check that migrations still match the model, then a container build that must answer `/health` before it passes.
- **Deploy** ([`deploy.yml`](.github/workflows/deploy.yml)) — publishes to GHCR on green, triggers the host's deploy hook, and polls `/health` until the new version is live.
- **Keep-alive** ([`keepalive.yml`](.github/workflows/keepalive.yml)) — pings `/health` every ten minutes so a free-tier container never cold-starts on a visitor.
- **Dependabot** — grouped weekly NuGet updates, monthly Actions and Docker.

---

## Running it

```bash
# Local, no dependencies: SQLite, seeded and bidding within seconds of startup
dotnet run --project src/BidPit.Web
# → http://localhost:5146

# Production-shaped: PostgreSQL, containerised
docker compose up --build
# → http://localhost:8088
```

```bash
dotnet test                                              # everything
dotnet test --filter "FullyQualifiedName!~Concurrent"    # skip the Docker-backed suite
```

The Testcontainers tests skip rather than fail when Docker is unavailable, so the unit
suite still runs on a machine without it. CI always has Docker, so they never silently
skip where it matters.

## Deploying

The image is the deploy artifact, so any container host that runs Docker works. There is a
[`render.yaml`](render.yaml) blueprint for **Render**, which has a free tier:

1. Push this repo to GitHub.
2. Render → **New → Blueprint** → pick the repo. It reads `render.yaml` and provisions the
   web service and the PostgreSQL database, wiring `DATABASE_URL` between them.
3. Set the GitHub repository variable `APP_URL` to the domain Render generates.

Nothing else. The app reads `DATABASE_URL` in the `postgres://` URI form platforms hand
out and converts it for Npgsql itself, binds whatever `PORT` the platform assigns, and
migrates and seeds on first boot — so the first request to a brand new deploy already
lands on a populated, actively bidding saleroom.

The same three conventions (`Dockerfile`, `PORT`, `DATABASE_URL`) are what Railway, Fly.io
and Heroku use, so those work from the same code with no changes.

**On free tiers.** Free instances sleep when idle, and a sleeping instance means a cold
start for whoever opens your link — which is exactly what
[`keepalive.yml`](.github/workflows/keepalive.yml) exists to prevent. Free managed
databases also tend to expire after a trial window. If that happens, delete the
`DATABASE_URL` variable: with no platform database the app falls back to SQLite inside the
container. State is then lost on every restart, but the bootstrapper immediately reseeds
the catalogue and the market maker starts bidding again, so the demo stays live. Losing
bid history on restart is an acceptable trade for a portfolio site, and it costs nothing.

## Layout

```
src/BidPit.Domain           Entities and the bidding rules. No dependencies.
src/BidPit.Infrastructure   EF Core, the bid engine, the background workers.
src/BidPit.Web              MVC controllers, Razor views, jQuery front end.
tests/BidPit.Tests          Unit tests on SQLite, concurrency tests on real PostgreSQL.
```

**Why jQuery.** The bid panel is a server-rendered partial that gets swapped in over
AJAX, so the server stays the single source of truth for what a bid state looks like and
the client only patches prices, counters and countdowns. That is a narrow enough job that
a SPA framework would be more moving parts, not fewer — and it is the stack a lot of
working .NET applications are actually built on.

**Configuration.** `Database:Provider` switches between `Sqlite` and `Postgres`.
Migrations are generated against PostgreSQL, the production provider; local SQLite
databases are disposable and built straight from the model.
