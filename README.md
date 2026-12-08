# ItWorx Knowledge Hub

**A self-hosted Markdown wiki for engineering and operations teams.** Keep service
handovers, architecture decisions, runbooks and project notes in one searchable
workspace. Private drafts, revision history and tested recovery help teams keep
that knowledge trustworthy as it changes.

[Quick start](#quick-start) · [Screenshots](#screenshots) · [API](#api-and-automation)
· [Contributing](CONTRIBUTING.md)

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

## Reporting vulnerabilities

Follow [SECURITY.md](SECURITY.md) for private vulnerability reporting.

## Contributing and license

Read [CONTRIBUTING.md](CONTRIBUTING.md) before proposing a change. The project is
proprietary under [LICENSE](LICENSE). Third-party dependencies retain their own
license terms.
