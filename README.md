# Pythia

- [Pythia](#pythia)
  - [Docker](#docker)
    - [Server Settings](#server-settings)
  - [Projects](#projects)
  - [Quick Start](#quick-start)
    - [Prerequisites](#prerequisites)
    - [Procedure](#procedure)
    - [API](#api)
  - [ANTLR](#antlr)
    - [Generating Code](#generating-code)

Pythia simple concordance search engine. For a general introduction see D. Fusi, _Text Searching Beyond the Text: a Case Study_, «Rationes Rerum» 15 (2020) 199-230. The implementation of the system here is more advanced, and query syntax was changed, but the approach is the same.

Please note that this system is work in progress. It is being refactored from an the older prototype, by progressively adding code and refining it.

📖 [Documentation](https://vedph.github.io/pythia-doc/)

Main features:

- _full stack architecture_, from database to business layer to web API and web frontend, all deployed in a Docker compose stack.

- _concordances-based_: designed from the ground up with concordances in mind: word locations here are not an afterthought or an additional payload attached to an existing location-less engine. The whole [architecture](./doc/model.md) is based on positions in documents, and these positions may also refer to other text structures besides words. In this higher abstraction level, a text is somewhat "dematerialized" into a set of token-based _positions_ linked to an open set of _metadata_. Rather than a long sequence of characters, a text is viewed as an abstract set of entities, each having any metadata, in most cases also including their position in the original text. These entities may represent documents, groups of documents (corpora), and words and any other textual structure (e.g. a verse, a strophe, a sentence, a phrase, etc.), with no limits, even when multiple structures overlap. Searching for a verse or a sentence, or whatever other textual structure is equal to searching for a word; and we can freely mix and combine these different entity types in a query.

- _minimal dependencies_: simple implementation with widely used standard technologies: the engine relies on a RDBMS, and is wrapped in a REST API. The only dependency is the database service. The index is just a standard RDBMS, so that you can easily integrate it into your own project. You might even bypass the search engine, and directly query or otherwise manipulate it via SQL.

- _flexible, modular and open_: designed to be totally configurable via external parameters: you decide every relevant aspect of the indexing pipeline (filtering, tokenization, etc.), and can use any kind of input format (e.g. plain text, TEI, etc.) and source (e.g. file system, BLOB storage, web resources etc.).

- [UDPipe plugins](docs/udp.md) to incorporate any subset of POS tagging data into the index.

## Docker

🐋 Before creating Docker images, ensure you have a buildx builder instance running that supports multi-arch:

```sh
docker buildx create --use --name multi-arch-builder || docker buildx use multi-arch-builder
docker buildx inspect --bootstrap
```

> To run natively on Linux VMs, macOS (both Intel and Apple Silicon), and Windows (via WSL2 or Docker Desktop)—`linux/amd64` and `linux/arm64` are the only two targets we need. Note that `docker buildx` automatically injects variables like `TARGETARCH` and `TARGETOS` into the scope of your build. In `Dockerfile` we pass these directly to the .NET CLI commands.

Build for multiple platforms and push directly to Docker Hub:

```sh
docker buildx build --platform linux/amd64,linux/arm64 -t vedph2020/pythia-api:5.0.5 -t vedph2020/pythia-api:latest --push .
```

(replace with the current version).

To **restore a database** when the container starts (so that you can play with a prebuilt index) you have two options:

- [restoring database from Docker compose](https://stackoverflow.com/questions/70879120/how-to-restore-postgresql-in-docker-compose)
- restore a database from a set of PostgreSQL binary files generated via bulk table copy (e.g. `COPY table TO STDOUT (FORMAT BINARY);`), have your dump files (one for each table in the database) in some folder in your host machine (e.g. `/opt/dump`), connect this folder to the container API via a volume, and set the corresponding environment variable (`DATA__SOURCEDIR`) to that volume. In this case, the API will import the dump files when its database has no documents (see [Data Initialization](#data-initialization)). Example:

```yml
pythia-api:
  # ...
  environment:
    # ...
    - DATA__SOURCEDIR=/opt/dump/
  volumes:
    - /opt/dump:/opt/dump
  networks:
    - pythia-network
```

Note that in Windows hosts you would need to quote a path including colons (e.g. `c:/data:/opt/dump`), which causes syntactic issues. You can use this [alternative syntax](https://www.reddit.com/r/docker/comments/hkx3s0/volume_mount_with_a_colon_in_the_path_with/):

```yml
volumes:
  - type: bind
    source: "c:/data"
    target: "/opt/dump"
```

> See also [this SO post](https://stackoverflow.com/questions/46166304/docker-compose-volumes-without-colon). Using my `dbtool`, the command is like this:

```bash
./dbtool bulk-write pythia c:/users/dfusi/desktop/pythia-bulk app_role,app_role_claim,app_user,app_user_claim,app_user_login,app_user_role,app_user_token,corpus,document,document_attribute,document_corpus,lemma,lemma_count,profile,span,span_attribute,word,word_count
```

### Data Initialization

The API initializes its database in the background (see `Fusi.Api.DataServices`), so that it starts listening at once, even when a large corpus is being imported:

1. if the database does not exist, it is created with the Pythia schema (an existing empty database, like the one created by the PostgreSQL container from `POSTGRES_DB`, just gets the schema).
2. if the database has no documents and `Data:SourceDir` has dump files (`NNNNN_table.bin`, as written by `pythia bulk-write`), they are imported in a **single transaction**: a failed import leaves no partial data, and is just retried at the next start. Identity sequences are then synchronized with the imported IDs.
3. once the data are ready, the stock user accounts (`StockUsers`) are seeded. This happens after the import, because the dumps include the accounts tables.

An existing database with documents is never changed, and a database containing tables not belonging to Pythia is never touched. A database with no documents and no dumps to import is ready (an empty corpus, e.g. to be filled by indexing).

Until the data are ready, all the API endpoints return 503 (with a `Retry-After` header while initializing). These endpoints are always available:

- `api/data-services/status`: the status of the Pythia data (`Initializing`, `Seeding`, `Ready`, `Unavailable`, `Failed`), with its message (e.g. the number of documents).
- `health`: all the health checks; `health/data`: the data only (503 unless they are ready). Use it e.g. for a Docker healthcheck.

The same seeding is available from the CLI, with `pythia import-dump <DIR> [-d DB] [--force]` and `pythia info [-d DB]` (see [CLI](docs/16-cli.md)).

### Server Settings

These API settings are relevant when deploying in a server. You can set them in `appsettings.json` or, more commonly, via environment variables in `docker-compose.yml` (a `:` in a setting path becomes `__`, and array items are numbered, e.g. `ForwardedHeaders:KnownNetworks[0]` is `FORWARDEDHEADERS__KNOWNNETWORKS__0`):

| setting                          | environment variable                 | default    | description                                                                                                                                                                                     |
| -------------------------------- | ------------------------------------ | ---------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `AllowedOrigins`                 | `ALLOWEDORIGINS__0`, ...             |            | the origins of the web app (CORS).                                                                                                                                                              |
| `Data:SourceDir`                 | `DATA__SOURCEDIR`                    |            | the directory with the dump files to import into a database without documents (see [Data Initialization](#data-initialization)).                                                               |
| `Data:EnableAutoInitialization`  | `DATA__ENABLEAUTOINITIALIZATION`     | `true`     | false to skip the data initialization, assuming that the database is ready.                                                                                                                     |
| `Data:InitializationDelaySeconds` | `DATA__INITIALIZATIONDELAYSECONDS`  | `0`        | the delay before initializing data. When not set, the legacy `SeedDelay` (`SEEDDELAY`) is used. Usually not required, as connection errors are retried.                                        |
| `Data:InitializationRetryCount`  | `DATA__INITIALIZATIONRETRYCOUNT`     | `10`       | the number of retries on transient errors, like a database not yet accepting connections.                                                                                                       |
| `Data:StopOnInitializationFailure` | `DATA__STOPONINITIALIZATIONFAILURE` | `true`   | true to stop the API when data initialization fails; false to keep it running, returning 503.                                                                                                   |
| `Jwt:SecureKey`                  | `JWT__SECUREKEY`                     |            | the key used to sign authentication tokens: **always replace it** in a server.                                                                                                                  |
| `Reader:IsFullTextDisabled`      | `READER__ISFULLTEXTDISABLED`         | `false`    | when true, the API never serves whole documents to non-admin users, but only the context of search results (e.g. for copyright reasons). Documents text, map and path endpoints return 403.     |
| `SearchExport:MaxRows`           | `SEARCHEXPORT__MAXROWS`              | `0`        | the maximum number of rows exported to CSV by a single search export request (0=unlimited). Set it when the API is public, to avoid long-running exports of very frequent terms.                |
| `ForwardedHeaders:KnownProxies`  | `FORWARDEDHEADERS__KNOWNPROXIES__0`  |            | the IP addresses of trusted reverse proxies, whose `X-Forwarded-For` header is used to get the client IP address (localhost is always trusted).                                                 |
| `ForwardedHeaders:KnownNetworks` | `FORWARDEDHEADERS__KNOWNNETWORKS__0` |            | the networks (CIDR, e.g. `172.16.0.0/12` for the default Docker networks) of trusted reverse proxies.                                                                                           |
| `RateLimit:IsDisabled`           | `RATELIMIT__ISDISABLED`              | `true`     | true to disable rate limiting.                                                                                                                                                                  |
| `RateLimit:PermitLimit`          | `RATELIMIT__PERMITLIMIT`             | `100`      | the number of requests allowed to each client (the authenticated user name, or the IP address for anonymous requests) in the time window. Further requests get 429 with a `Retry-After` header. |
| `RateLimit:QueueLimit`           | `RATELIMIT__QUEUELIMIT`              | `0`        | the number of requests over the limit which are queued (rather than rejected) until the next time window.                                                                                       |
| `RateLimit:TimeWindow`           | `RATELIMIT__TIMEWINDOW`              | `00:01:00` | the rate limit time window, as `HH:MM:SS`.                                                                                                                                                      |

⚠️ **Rate limiting and reverse proxies**: anonymous clients are identified by their IP address, so the rate limiter works only when the API sees the real client address. When a reverse proxy in the host (e.g. NGINX providing HTTPS) forwards requests to the API container, or in some Docker setups even without a proxy, the API sees the same address (the proxy's or the Docker gateway's, like `172.18.0.1`) for all the requests, so that all the users share a single quota and quickly hit the limit. To avoid this:

1. have the proxy set the `X-Forwarded-For` header (Apache's `mod_proxy` does it automatically; in NGINX add `proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;` and `proxy_set_header X-Forwarded-Proto $scheme;`).
2. trust the proxy: with a dockerized proxy (like nginx-proxy) set the subnet of the Docker network shared by the proxy and the API, e.g. `FORWARDEDHEADERS__KNOWNNETWORKS__0=172.30.0.0/16` (create the network with an explicit subnet, like `docker network create --subnet 172.30.0.0/16 nginx-proxy`); with a proxy in the host, requests reach the container from the Docker network gateway, so set `172.16.0.0/12` (the default Docker networks) or the specific address.
3. publish the API port to localhost only (e.g. `127.0.0.1:5000:8080`), so that the API can be reached only via the proxy, and nobody can fake the `X-Forwarded-For` header to evade the limit.

To check the result, look at the `Rate limit key: ...` debug lines in the API log while using the app from different machines: each anonymous user should have a different IP address.

## Projects

```mermaid
graph LR;

Corpus.Api.Controllers --> Corpus.Core
Corpus.Api.Controllers --> Corpus.Api.Models
Corpus.Api.Models --> Corpus.Core
Corpus.Core --> Fusi.Tools
Corpus.Core.Plugin --> Fusi.Text
Corpus.Core.Plugin --> Fusi.Tools.Configuration
Corpus.Core.Plugin --> Fusi.Xml
Corpus.Core.Plugin --> Fusi.Xml.Extras
Corpus.Core.Plugin --> Corpus.Core
Corpus.Sql --> Corpus.Core
Corpus.Sql --> Fusi.Tools.Configuration
Corpus.Sql.MsSql --> Corpus.Core
Corpus.Sql.MsSql --> Corpus.Sql
Corpus.Sql.PgSql --> Corpus.Core
Corpus.Sql.PgSql --> Corpus.Sql
pythia --> Fusi.DbManager.PgSql
pythia --> Fusi.OpenXml
pythia --> Fusi.Tools
pythia --> Fusi.Tools.Configuration
pythia --> Fusi.Xml.Extras
pythia --> Corpus.Core
pythia --> Pythia.Cli.Core
pythia --> Pythia.Cli.Plugin
pythia --> Pythia.Core.Plugin
pythia --> Pythia.Core
pythia --> Pythia.Sql.PgSql
pythia --> Pythia.Sql
pythia --> Pythia.Udp.Plugin
pythia --> Pythis.Xlsx.Plugin
PythiaApi --> MessagingApi
PythiaApi --> Corpus.Api.Controllers
PythiaApi --> Corpus.Api.Models
PythiaApi --> Corpus.Core
PythiaApi --> Corpus.Core.Plugin
PythiaApi --> Corpus.Sql.PgSql
PythiaApi --> Pythia.Api.Controllers
PythiaApi --> Pythia.Api.Models
PythiaApi --> Pythia.Api.Services
PythiaApi --> Pythia.Core.Plugin
PythiaApi --> Pythia.Core
PythiaApi --> Pythia.Sql.PgSql
PythiaApi --> Pythia.Sql
PythiaApi --> Fusi.Api.Auth.Controllers
PythiaApi --> Fusi.DbManager.PgSql
PythiaApi --> Fusi.Tools
Pythia.Api.Controllers --> Corpus.Api.Controllers
Pythia.Api.Controllers --> Corpus.Core
Pythia.Api.Controllers --> Pythia.Api.Models
Pythia.Api.Controllers --> Pythia.Api.Services
Pythia.Api.Models --> Fusi.Api.Auth.Controllers
Pythia.Api.Models --> Fusi.Api.Auth.Models
Pythia.Api.Models --> Fusi.Api.Auth.Services
Pythia.Api.Models --> Corpus.Core
Pythia.Api.Models --> Pythia.Core
Pythia.Api.Services --> Fusi.DbManager.PgSql
Pythia.Api.Services --> Corpus.Core
Pythia.Api.Services --> Pythia.Api.Models
Pythia.Api.Services --> Pythia.Cli.Core
Pythia.Api.Services --> Pythia.Core.Plugin
Pythia.Api.Services --> Pythia.Sql.PgSql
Pythia.Cli.Core --> Pythia.Core
Pythia.Cli.Plugin.Chiron --> Fusi.UDPipe
Pythia.Cli.Plugin.Chiron --> Corpus.Core.Plugin
Pythia.Cli.Plugin.Chiron --> Corpusl.Sql.PgSql
Pythia.Cli.Plugin.Chiron --> Pythia.Cli.Core
Pythia.Cli.Plugin.Chiron --> Pythia.Core.Plugin
Pythia.Cli.Plugin.Chiron --> Pythis.Sql.PgSql
Pythia.Cli.Plugin.Chiron --> Pythia.Sql
Pythia.Cli.Plugin.Chiron --> Pythia.Udp.Plugin
Pythia.Cli.Plugin.Standard --> Corpus.Core.Plugin
Pythia.Cli.Plugin.Standard --> Corpus.Sql.PgSql
Pythia.Cli.Plugin.Standard --> Pythia.Cli.Core
Pythia.Cli.Plugin.Standard --> Pythia.Core.Plugin
Pythia.Cli.Plugin.Standard --> Pythia.Sql.PgSql
Pythia.Cli.Plugin.Standard --> Pythia.Udp.Plugin
Pythia.Cli.Plugin.Standard --> Pythia.Xlsx.Plugin
Pythia.Cli.Plugin.Udp --> Fusi.UDPipe
Pythia.Cli.Plugin.Udp --> Corpus.Core.Plugin
Pythia.Cli.Plugin.Udp --> Corpus.Sql.PgSql
Pythia.Cli.Plugin.Udp --> Pythia.Cli.Core
Pythia.Cli.Plugin.Udp --> Pythia.Core.Plugin
Pythia.Cli.Plugin.Udp --> Pythia.Core
Pythia.Cli.Plugin.Udp --> Pythia.Sql.PgSql
Pythia.Cli.Plugin.Udp --> Pythia.Sql
Pythia.Cli.Plugin.Udp --> Pythia.Udp.Plugin
Pythia.Cli.Plugin.Xlsx --> Pythia.Cli.Core
Pythia.Cli.Plugin.Xlsx --> Pythia.Core.Plugin
Pythia.Cli.Plugin.Xlsx --> Pythia.Sql.PgSql
Pythia.Cli.Plugin.Xlsx --> Pythia.Xlsx.Plugin
Pythia.Core --> Fusi.Tools
Pythia.Core --> Fusi.Tools.Configuration
Pythia.Core --> Fusi.Xml.Extras
Pythia.Core --> Fusi.Text
Pythia.Core --> Fusi.Xml
Pythia.Core.Plugin --> Corpus.Core.Plugin
Pythia.Core.Plugin --> Pythia.Core
Pythia.Sql --> Fusi.Tools.Configuration
Pythia.Sql --> Corpus.Sql
Pythia.Sql --> Pythia.Core
Pythia.Sql.PgSql --> Corpus.Sql.PgSql
Pythia.Sql.PgSql --> Pythia.Sql
Pythia.Udp.Plugin --> Fusi.UDPipe
Pythia.Udp.Plugin --> Pythia.Core.Plugin
Pythia.Udp.Plugin --> Pythia.Core
Pythia.Xlsx.Plugin --> Pythia.Core
```

## Quick Start

For a more realistic example you can see [this page](./doc/example.md).

### Prerequisites

The only prerequisite is having a PostgreSQL service.

To launch a PostgreSQL service without installing it, any up-to-date PostgreSQL image is fine. You can easily run a container like this (in this sample, I created a folder in my drive at `c:\data\pgsql` to host data outside the container):

```bash
docker run --volume postgresData://c/data/pgsql -p 5432:5432 --name postgres -e POSTGRES_PASSWORD=postgres -d postgres
```

💡 For newcomers, here is how you can quickly dump and restore a database using PostgreSQL client tools:

- **dumping** database to file (adjust path to dump file accordingly):

```bash
pg_dump --username=postgres -f c:/users/dfusi/desktop/pythia.sql pythia
```

- **restoring** database from file (adjust path to dump file accordingly):

```bash
psql -U postgres -d pythia -f c:/users/dfusi/desktop/pythia.sql
```

### Procedure

(1) use the pythia CLI to create a Pythia database, named `pythia` (or whatever name you prefer):

```bash
./pythia create-db -c
```

(the `-c`lear option ensures that you start with a blank database, should the database already be present; so you can repeat this command later if you want to reset the database and start from scratch).

(2) add to this database the sample profile you find in `Assets/sample.json` (in this sample, I placed a copy of it in my desktop under a folder named `pythia`):

```bash
./pythia add-profiles c:/users/dfusi/desktop/pythia/sample.json
```

You should find a profile with id `sample` in the `profile` table.

(3) index the sample.xml TEI document you find in `Assets/sample.xml` (I copied it in my desktop as above):

```bash
./pythia index sample c:/users/dfusi/desktop/pythia/sample.xml -o
```

To index the document without saving data into the target database, just for diagnostic purposes, you can add the `-p` (=preflight) option.

You can interactively build SQL query or run it from the CLI tool with the commands:

```bash
./pythia build-sql

./pythia query pythia
```

In the second command, used to run queries, you must specify the database name.

### API

To run the API with the sample, 1-document database, you can generate the binary dump of its tables using my dbtool CLI app like:

```bash
./dbtool bulk-write pythia c:/users/dfusi/desktop/pythia-bulk app_role,app_role_claim,app_user,app_user_claim,app_user_login,app_user_role,app_user_token,corpus,document,document_attribute,document_corpus,lemma,lemma_count,profile,span,span_attribute,word,word_count
```

You then have to place these files under the folder specified in the API configuration variable `Data:SourceDir`: they are imported when the database has no documents (see [Data Initialization](#data-initialization)). Alternatively, import them with `./pythia import-dump <DIR>`.

## ANTLR

🔬 The ANTLR grammar for the Pythia query language is in `Pythia.Core/Query/PythiaQuery.g4`.

To play with the grammar, you can use the [ANTLR4 lab](http://lab.antlr.org/):

1. paste the grammar in the left pane under the heading "Parser". Also, ensure to clear the "Lexer" pane completely.
2. in the "Start rule" field, enter `query`.
3. type your expression in the "Input" pane, and click the "Run" button.

### Generating Code

In a Linux environment, you can generate the parser and lexer classes with [antlr4-tools](https://github.com/antlr/antlr4-tools):

```bash
# install pip if not present
apt install python3-pip

# install antlr4-tools
pip install antlr4-tools

# generate C# code
antlr4 -Dlanguage=CSharp -visitor -package Pythia.Core.Query pythia.g4
```

This should generate:

- pythiaLexer.cs
- pythiaParser.cs
- pythiaBaseVisitor.cs
- pythiaVisitor.cs
- pythiaBaseListener.cs
- pythiaListener.cs
