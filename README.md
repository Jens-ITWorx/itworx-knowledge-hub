# ItWorx Knowledge Hub

**A self-hosted Markdown wiki for engineering and operations teams.** Keep service
handovers, architecture decisions, runbooks and project notes in one searchable
workspace. Private drafts, revision history and tested recovery help teams keep
that knowledge trustworthy as it changes.

[Quick start](#quick-start) · [Screenshots](#screenshots) · [Architecture](#architecture)
· [API](#api-and-automation) · [Documentation](#documentation) · [Contributing](CONTRIBUTING.md)

## Screenshots

**Read and navigate a Markdown guide** with the knowledge tree, document outline
and related pages at hand.

![Dark Knowledge Hub workspace showing a synthetic service handover guide, its knowledge tree and document outline](docs/assets/screenshots/03-knowledge.png)

<details>
<summary>Operations overview</summary>

![Operations dashboard summarizing the demo workspace](docs/assets/screenshots/02-dashboard.png)

</details>

<details>
<summary>Mobile reader</summary>

<img src="docs/assets/screenshots/09-mobile-reader.png" alt="Mobile view of the synthetic service handover guide" width="270">

</details>

**Track project context** beside the wiki, including ownership, milestones and
evidence of progress. [View the project workspace screenshot](docs/assets/screenshots/08-project-workspace.png).

Screenshots were captured from the running v3.7.0-rc.1 application using a local
workspace seeded with fictional documents and projects.

## What you can do

| Workspace | Everyday tasks |
| --- | --- |
| Knowledge base | Organize Markdown pages in a hierarchy, search titles, tags and content, then publish drafts with revision history. |
| Projects | Keep current state, milestones, decisions, updates and linked documents in a project dossier. |
| Runbooks | Document operational steps and validation evidence alongside the affected project or service. |
| Administration | Set access, create scoped API credentials, review audit events and verify restores to a clean target. |

## Quick start

Install Docker with Compose.

```bash
cp .env.example .env
# Set a strong, unique POSTGRES_PASSWORD in .env.
docker compose up --build -d
```

Open `http://localhost:1240` and complete the one-time owner setup. Create a
knowledge page, save an edit, and look through its revisions. Add a project
dossier when you need to connect documents with milestones or decisions.

Compose starts the application and PostgreSQL. The database stays on a Docker
network. For a production deployment, follow the
[Compose configuration](docker-compose.yml) and the
[backup and restore guide](docs/guides/back-ups-herstel-en-unraid-beheer.md).
Deploy behind a trusted TLS reverse proxy and verify a clean-target restore
before relying on backups.

## Import existing knowledge

The LeafWiki workflow previews pages, attachments and conflicts before importing.
The source stays read-only. Keep the import identifier for verification and
rollback.

## Architecture

ASP.NET Core serves the React client and versioned REST API in one container.
PostgreSQL stores application records and powers full-text search. Uploads are
validated by file signature and stored by SHA-256 on a persistent volume.
Backups capture the database and attachments together.

The backend is a modular monolith with strict project boundaries:

| Path | Contents |
| --- | --- |
| `src/backend/ItWorx.KnowledgeHub.Domain` | Entities, value objects and domain rules |
| `src/backend/ItWorx.KnowledgeHub.Application` | Use cases, authorization and ports |
| `src/backend/ItWorx.KnowledgeHub.Contracts` | `/api/v1` request and response DTOs |
| `src/backend/ItWorx.KnowledgeHub.Infrastructure` | EF Core, PostgreSQL, storage, jobs and integrations |
| `src/backend/ItWorx.KnowledgeHub.Api` | ASP.NET Core host, endpoints and the built SPA |
| `src/frontend` | React and Vite single-page application |
| `tests/backend`, `tests/e2e` | xUnit, Testcontainers and Playwright suites |
| `tools/leafwiki-inspector` | Read-only LeafWiki source inspection |
| `deploy` | Dockerfile, backup and observability configuration |
| `docs` | Product specification, guides, API contract and decisions |

Domain and Application do not depend on Infrastructure or the UI; the
architecture tests enforce this.

## API and automation

Start with the [OpenAPI contract](docs/api/openapi.yaml). Create a scoped service
account for external integrations. Content updates use ETags with `If-Match`,
and supported create operations accept `Idempotency-Key`.

The application supports private drafts and published workspace pages. Real-time
coediting, anonymous public pages, runbook execution and MCP transport are
outside the current scope.

## Development and verification

Use Node.js 24, Corepack and the .NET SDK pinned in [global.json](global.json).

```bash
corepack pnpm install --frozen-lockfile
dotnet test ItWorx.KnowledgeHub.slnx
corepack pnpm --filter @itworx/knowledge-hub-web test
corepack pnpm --filter @itworx/knowledge-hub-web build
```

Integration tests use a disposable PostgreSQL container through Testcontainers.
Browser tests require an isolated application stack with synthetic data.

## Documentation

| Guide | Topic |
| --- | --- |
| [First installation and sign-in](docs/guides/eerste-installatie-en-aanmelden.md) | Owner setup, accounts and SSO |
| [Writing and managing pages](docs/guides/pagina-s-schrijven-en-beheren.md) | Editing, drafts and publishing |
| [Search, history and labels](docs/guides/zoeken-geschiedenis-en-labels.md) | Finding and organizing knowledge |
| [Projects, decisions and runbooks](docs/guides/projecten-beslissingen-en-runbooks.md) | Project dossiers |
| [Attachments and LeafWiki import](docs/guides/bijlagen-en-leafwiki-import.md) | Uploads and migration |
| [Adding documents and intake](docs/guides/documenten-toevoegen-en-intake.md) | Reviewed document intake |
| [Service accounts and automation](docs/guides/service-accounts-en-automatisering.md) | Scoped API access |
| [Backups, restore and Unraid](docs/guides/back-ups-herstel-en-unraid-beheer.md) | Recovery and operations |
| [Operational runbooks](docs/guides/operationele-runbooks-overzicht.md) | Day-to-day operations |

User guides are written in Dutch (`nl-BE`), the primary locale of the interface.

| Area | Start here |
| --- | --- |
| Product and scope | [Product vision](docs/00-product-vision.md), [scope and non-goals](docs/01-scope-and-non-goals.md) |
| Architecture | [System architecture](docs/06-system-architecture.md), [domain model](docs/07-domain-model.md), [database schema](docs/08-database-schema.md) |
| Security | [Authentication and security](docs/12-auth-security.md), [threat model](docs/26-threat-model.md) |
| API | [API contract](docs/09-api-contract.md), [OpenAPI](docs/api/openapi.yaml), [MCP readiness](docs/24-mcp-readiness.md) |
| Operations | [Backup and restore](docs/18-backup-restore.md), [observability](docs/19-observability.md), [testing strategy](docs/22-testing-strategy.md) |

## Reporting vulnerabilities

Follow [SECURITY.md](SECURITY.md) for private vulnerability reporting.

## Contributing and license

Read [CONTRIBUTING.md](CONTRIBUTING.md) before proposing a change.

ItWorx Knowledge Hub is free software under the
[GNU Affero General Public License v3.0 or later](LICENSE). If you run a modified
version as a network service, you must offer its users the source of that
version. [NOTICE](NOTICE) lists the parts that this license does not cover, such
as the bundled project logos. Third-party dependencies keep their own licenses.
