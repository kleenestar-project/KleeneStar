![KleeneStar](https://raw.githubusercontent.com/kleenestar-project/.github/main/docs/assets/img/banner.png)

# Architecture Concept

The architecture of **KleeneStar** follows a core-plus-plugins model that separates central cross-cutting functions from domain-focused extensions. This principle forms the basis for a modular and maintainable platform.

This document describes the architecture as it is built. What the concept foresees beyond that stands in the chapter [Planned](#planned) and nowhere else; a statement outside of it holds for the present code.

## Core

The core (`KleeneStar.Core`) forms the technical and organizational foundation of the platform. It provides the services every plugin uses - accounts, permissions, objects, workflows, history, search, notifications - together with the web interface and the REST API. The data model (`KleeneStar.Model`) is a library of its own, which the core and the plugins share.

## Plugins

Plugins are assemblies that the host loads at start. They build on the core: they call its managers, contribute to its extension points, and add pages and endpoints of their own.

|Plugin                    |Contributes
|--------------------------|---------------------------------------------------------------------
|`KleeneStar.Portal`       |Customer portal, a second application in the same host
|`KleeneStar.Automation`   |Rules, a persistent job queue and the worker that runs it
|`KleeneStar.Integration`  |Incoming and outgoing webhooks (GitLab, Jenkins, Automic, generic)
|`KleeneStar.Mail`         |Outgoing mail over SMTP, incoming mail over IMAP
|`KleeneStar.Calendar`     |Appointments and the calendar of a workspace
|`KleeneStar.Poll`         |Scheduling polls and decisions
|`KleeneStar.Mcp`          |Access for AI clients over the Model Context Protocol
|`KleeneStar.Scim`         |Provisioning of accounts and groups by an identity provider (SCIM 2.0)
|`KleeneStar.Ldap`         |Sign-in and account synchronization with LDAP and Active Directory
|`KleeneStar.Templates`    |Workspace templates
|`KleeneStar.Theme`        |Seasonal colour schemes
|`KleeneStar.Help`         |The help workspace

Plugins depend on the core. Two of them build on another plugin (integration and mail use the automations). A plugin can be added or left out without a change to the core; the core never refers to one.

Two further plugins are optional and no part of the host. They live in repositories of their own and are installed as a package into the `packages` folder of the server: `KleeneStar.Import.Atlas` (import from Jira and Confluence, repository [KleeneStar.Atlas](https://github.com/ReneSchwarzer/KleeneStar.Atlas)) and `KleeneStar.Diagram` (diagrams drawn with draw.io, repository [KleeneStar.Diagram](https://github.com/ReneSchwarzer/KleeneStar.Diagram)).

## Architecture Diagrams

The architecture diagrams illustrate the structure and embedding of **KleeneStar** from both an external and an internal perspective.

### Context Diagram (System in Its Environment)

The context diagram shows how **KleeneStar** interacts with its users and with external systems. Identity providers are connected over LDAP and OpenID Connect and may maintain accounts over SCIM. Other systems exchange data over the REST API, webhooks, mail and imports. Users work in the web interface or, as customers, in the portal.

```
╔══════════════════════════════════════════════════════════════════════════════════════╗
║                               KleeneStar – Context Diagram                           ║
╠══════════════════════════════════════════════════════════════════════════════════════╣
║                                                                                      ║
║         ┌──────────────────────────────────────────────────────┐                     ║
║         │                    External Systems                  │                     ║
║         │ (LDAP, AD, OpenID Connect, SCIM, webhooks, mail, AI) │                     ║
║         └──────────────▲───────────────────────────────────────┘                     ║
║                        │                                                             ║
║                        │ Authentication / Data Integration                           ║
║                        │                                                             ║
║ ┌──────────────────────┴───────────────────────────────────────────────────────────┐ ║
║ │                              KleeneStar (one process)                            │ ║
║ ├──────────────────────────────────────────────────────────────────────────────────┤ ║
║ │ ┌────────────────────────────────┐   ┌─────────────────────────────────────────┐ │ ║
║ │ │              Core              │   │                 Plugins                 │ │ ║
║ │ │────────────────────────────────│   │─────────────────────────────────────────│ │ ║
║ │ │ • Authentication               │   │ • Customer Portal                       │ │ ║
║ │ │ • Authorization                │   │ • Automation, Integration, Mail         │ │ ║
║ │ │ • Knowledge, issues, assets    │   │ • Calendar, Polls                       │ │ ║
║ │ │ • Workflows, history, audit    │   │ • LDAP, SCIM, MCP                       │ │ ║
║ │ │ • Search (WQL)                 │   │ • Import, Templates, Theme, Help        │ │ ║
║ │ │ • REST API                     │   └─────────────────────────────────────────┘ │ ║
║ │ │ • Internationalization (i18n)  │                                               │ ║
║ │ └────────────────────────────────┘                                               │ ║
║ │                       ┌──────────────────────────┐                               │ ║
║ │                       │     Database (SQLite)    │                               │ ║
║ │                       └──────────────────────────┘                               │ ║
║ └─────────────────────▲────────────────────────────────────────────────────────────┘ ║
║                       │                                                              ║
║                       │ Access via UI / API                                          ║
║                       │                                                              ║
║            ┌──────────┴──────────────────────────────────────────────┐               ║
║            │                          Users                          │               ║
║            │ (Internal Staff, Customers, Partners, Administrators)   │               ║
║            └─────────────────────────────────────────────────────────┘               ║
║                                                                                      ║
║ Legend:                                                                              ║
║ ▲ / ▼  = Data or control flow                                                        ║
╚══════════════════════════════════════════════════════════════════════════════════════╝
```

### Component Diagram (Host, Core, Plugins)

The host is a small executable that starts the **WebExpress** server. WebExpress discovers plugins, applications, pages, fragments and endpoints by attribute. The core application wires the managers, migrates the database and writes the base data; the plugins follow. Core and plugins run in one process and share one database.

```
╔══════════════════════════════════════════════════════════════════════════════════════╗
║                       KleeneStar – Core-Plus-Plugins Architecture                    ║
╠══════════════════════════════════════════════════════════════════════════════════════╣
║                                                                                      ║
║ ┌──────────────────────────────────────────────────────────────────────────────────┐ ║
║ │ Host (KleeneStar)          settings, packages, runtime data                      │ ║
║ └──────────────────────────────────────┬───────────────────────────────────────────┘ ║
║ ┌──────────────────────────────────────▼───────────────────────────────────────────┐ ║
║ │ WebExpress                 HTTP server, plugins, pages, REST bases, WQL, tokens  │ ║
║ └──────┬──────────────────────────────────────────────────┬────────────────────────┘ ║
║ ┌──────▼──────────────────────────────┐ ┌─────────────────▼────────────────────────┐ ║
║ │ KleeneStar.Core                     │ │ Plugins                                  │ ║
║ ├─────────────────────────────────────┤ ├──────────────────────────────────────────┤ ║
║ │ • Pages, fragments, REST endpoints  │ │ • Pages, fragments, REST endpoints       │ ║
║ │ • Managers (one per concept)        ◄─┤ • Calls to the managers of the core      │ ║
║ │ • Extension points (catalogs)       ◄─┤ • Items for the extension points         │ ║
║ │ • .NET events of the managers       ├─► • Subscriptions to these events          │ ║
║ └──────┬──────────────────────────────┘ └─────────────────┬────────────────────────┘ ║
║ ┌──────▼──────────────────────────────────────────────────▼────────────────────────┐ ║
║ │ KleeneStar.Model           entities, EF Core context, queries                    │ ║
║ ├──────────────────────────────────────────────────────────────────────────────────┤ ║
║ │ KleeneStar.Model.Sqlite    provider and migrations                               │ ║
║ └──────────────────────────────────────────────────────────────────────────────────┘ ║
║                                                                                      ║
║ Legend:                                                                              ║
║ ▲ / ▼  = Data or control flow                                                        ║
╚══════════════════════════════════════════════════════════════════════════════════════╝
```

### Extension Points

An extension point is a manager of the core that holds a catalog of items: object kinds and renderers, authentication sources, insight tabs, dashboard widgets, export formats, import sources, hierarchy rules, workspace templates, database seeds, workflow rules. A plugin contributes an item as a class that implements the contract; WebExpress finds it when it loads the plugin. The catalog is therefore the list of what an installation offers, and there are no enumerations to extend.

### Events and Background Work

There is no message broker. Changes are announced in two ways:

- **Within the process:** the managers raise ordinary .NET events (`ObjectAdded`, `CommitAdded`, `TransitionExecuted`, `CommentAdded`, …) after a change was stored. The audit log, the notifications, the live updates of open pages and the automations subscribe to them.
- **Durably:** what must survive a restart is written to the database first. The automation plugin keeps a job queue with leases and repeats failed jobs; the mail plugin keeps an outbox and repeats failed deliveries. Webhooks to other systems are an action of the automations and share their queue.

Example: a person closes an issue. The workflow manager stores the new state as a commit and raises `TransitionExecuted`. An automation that waits for this transition puts a job into its queue; its worker sends a mail through the outbox and calls a webhook of another system. When that system does not answer, the job is repeated later.

### Search

Search is driven by **WQL**, the query language of WebExpress. An expression is parsed and translated into a query of the database, narrowed to what the caller may see. It covers the attributes and fields of the objects, their relations, their history, and with `~ "text"` all their texts ([search](../../KleeneStar.Core/docs/kleenestar.search.md)). There is no index beside the database.

## Architectural Principles and Guidelines

These principles are the framework for decisions in design, implementation, and operations.

### Foundational Design Principles

- **Loose coupling:** The core knows no plugin. Plugins reach the core through its managers, its extension points and its events.
- **API-first:** The web interface works on the same versioned REST API that other systems use.
- **Security-by-design:** Pages and endpoints check the permission of the caller on the server, reads are narrowed to what the caller may see, administration fails closed, and changes are recorded in a hash-chained audit log.
- **Configuration over customization:** Server, database, sign-in and plugins are configured in JSON files, which can be versioned, and in environment variables. Classes, fields, workflows, forms and permissions are maintained in the web interface and stored in the database; workspaces with all of that are exported and imported as archives.
- **Testability:** Every repository has its own test project; the host is tested as a running process. The [CI workflow](../.github/workflows/ci.yml) builds the solution and runs all tests for every pull request and every commit on `develop` and `main`.

### Technological Guardrails

- **Protocols:** HTTP and HTTPS with JSON for the API, WebSocket for live updates of open pages; LDAP, OpenID Connect, SCIM 2.0, SMTP, IMAP, iCalendar and the Model Context Protocol where a plugin connects to other systems.
- **Frameworks:** **WebExpress** as the platform base, Entity Framework Core for the data access. New code uses the .NET framework and the packages already in use, no further libraries.
- **Data and configuration formats:** JSON for data exchange and configuration; CSV, PDF and iCalendar for exports. The settings are files in the directory `settings` of the host, read through the .NET configuration model. In containers they are mounted as a volume or overridden through environment variables prefixed `WEBEXPRESS_`. All text is UTF-8.

### Quality Attributes

- **Scalability:** One process serves an installation; it grows with the processor and memory of its machine. How far this carries is measured in the [capacity report](kleenestar.capacity.md).
- **Extensibility:** New plugins are added without changing existing components.
- **Maintainability:** One manager, one part of the data access and one concept document per concept.
- **Accessibility:** The interface follows WCAG 2.1, level AA ([accessibility](../../KleeneStar.Core/docs/kleenestar.accessibility.md)).
- **Recoverability:** Scheduled backups of the database and a tested way back ([recovery](../../KleeneStar.Core/docs/kleenestar.recovery.md)).

## Technology Stack and Infrastructure

### Programming Languages, Frameworks, and Database

- **Programming language:** C# for core, model and plugins. In the browser vanilla JavaScript without frontend frameworks.
- **Runtime:** .NET 11. It is a release with standard-term support, not a long-term support (LTS) release; the project moves to the next release while .NET 11 is supported.
- **Web server:** WebExpress on ASP.NET Core's Kestrel.
- **Database:** SQLite through Entity Framework Core. The data access is separated from the database: a provider is an assembly that opens the context and carries the migrations, named in the settings. `KleeneStar.Model.Sqlite` is the only provider there is.

### Target Environments

- **On-premises:** The host runs as a process on Windows, Linux and macOS, installed from the sources by the install scripts.
- **Container:** A Dockerfile and a Compose file build and run the image for `linux/amd64` and `linux/arm64` ([docker](../docker/README.md)). Any environment that runs a container with a persistent volume can host it, Kubernetes included; [health](../../KleeneStar.Core/docs/kleenestar.health.md) shows a deployment.
- **One replica:** The database is a file. An installation therefore runs as exactly one instance; two instances on one database file would damage it. An update replaces the instance, which interrupts the service for the time of a start.
- **Health probes:** Every instance answers the unauthenticated WebExpress endpoint `/health` with `200` or `503`. The framework contributes the state of the host, including whether every application could be created; each plugin contributes checks for the dependencies it cannot serve without (the core: database and schema, sign-in settings). The response carries no diagnostics - those go to the server log. The Dockerfile declares it as `HEALTHCHECK`, Kubernetes uses it for startup and readiness probes and `/health/live` - the framework conditions alone - for liveness.

## Integration and Communication Patterns

### API

- **REST:** Resource-oriented endpoints with JSON, the only paradigm of the API.
- **Versioning:** The version is part of the path: `/kleenestar/api/1/…` for the core, `/kleenestar/<plugin>/api/1/…` for a plugin, `/portal/api/1/…` for the portal.
- **Authentication:** A session of the web interface or a bearer token. Personal access tokens carry the scopes their owner chose; webhooks and SCIM connections have tokens of their own.
- **Authorization:** Permissions are bundled into policies, and policies are granted to groups, organizations or accounts on a workspace, a class or an insight.
- **Transport:** HTTPS is configured at the listener of the host or at a reverse proxy in front of it.
- **Documentation:** The endpoints are described in the concept documents of their area.

Example: `POST /kleenestar/api/1/objects` creates an object. The client sends the class and the field values as JSON; the server checks the permission, validates the values, stores the object with its first commit and answers with its key and address.

### Interfaces to Third-Party Systems

|Direction |Means
|----------|-----------------------------------------------------------------------------------------------
|In        |REST API, webhooks, mail (becomes an object or a comment), scheduled imports (CSV, JSON, database), SCIM, MCP; import from Jira and Confluence as an optional plugin
|Out       |Webhooks, mail, exports (CSV, JSON, PDF, iCalendar), export of whole workspaces

Example: a build server reports a failed build to an incoming webhook. An automation creates an issue from it and assigns it to the team of the workspace.

## Planned

The following parts belong to the concept and are **not implemented**. They are listed so that decisions of today do not stand in their way.

|Topic                    |Planned
|-------------------------|--------------------------------------------------------------------------------
|Further databases        |Providers for Microsoft SQL Server and PostgreSQL. The contract for a provider exists, the assemblies do not.
|Horizontal scaling       |Several instances behind a load balancer, updates without interruption, active/passive redundancy. It needs a database server first; start-up and background workers already take locks for it.
|Kubernetes packaging     |Helm charts and automatic scaling.
|SAML                     |Sign-in over SAML. OpenID Connect and LDAP are implemented.
|Message broker           |Publishing events to a broker such as RabbitMQ or Apache Kafka, so that other systems can subscribe. Webhooks serve this today.
|Search index             |An index beside the database for full-text search in large installations.
|OpenAPI                  |A generated, versioned description of the REST API.
|Further API styles       |gRPC between services and GraphQL for flexible queries.
|Configuration as code    |Definitions of classes, workflows and permissions as files under version control. The export of a workspace serves this in part today.
|LTS release of .NET      |Moving to a long-term support release when one succeeds .NET 11.

## Conclusion

Through its modular architecture and the consistent separation of core and plugins, **KleeneStar** provides a flexible and secure platform for knowledge- and project-based work environments. It runs as one process with one database file, which keeps installation and operation simple and ensures full data sovereignty. Larger installations are prepared by the separation of the data access, and are the subject of the planned parts above.
