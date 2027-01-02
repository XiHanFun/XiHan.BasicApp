<div align="center">

<img src="./assets/banner.png" alt="XiHan.BasicApp, a beautiful general-purpose admin kernel on .NET + Vue, ready out of the box" />

<h3>A beautiful general-purpose admin kernel, ready out of the box, the top pick for the AI era</h3>

<p>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/actions/workflows/ci.yml"><img alt="CI" src="https://img.shields.io/github/actions/workflow/status/XiHanFun/XiHan.BasicApp/ci.yml?branch=dev&style=flat-square&label=CI" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/releases"><img alt="Release" src="https://img.shields.io/github/v/release/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Release&color=1f6feb" /></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white" />
  <img alt="Vue" src="https://img.shields.io/badge/Vue-4FC08D?style=flat-square&logo=vuedotjs&logoColor=white" />
  <a href="./LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/XiHanFun/XiHan.BasicApp?style=flat-square&color=green" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/stargazers"><img alt="GitHub Stars" src="https://img.shields.io/github/stars/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Stars&color=1f6feb" /></a>
  <a href="https://gitee.com/XiHanFun/XiHan.BasicApp"><img alt="Gitee Stars" src="https://gitee.com/XiHanFun/XiHan.BasicApp/badge/star.svg" /></a>
  <a href="https://gitcode.com/XiHanFun/XiHan.BasicApp"><img alt="GitCode Stars" src="https://gitcode.com/XiHanFun/XiHan.BasicApp/star/badge.svg" /></a>
</p>

<p>
  <a href="https://basicapp.docs.xihanfun.com"><b>Docs</b></a> ·
  <a href="https://basicapp.xihanfun.com"><b>Live Demo</b></a> ·
  <a href="#getting-started"><b>Getting Started</b></a> ·
  <a href="#feature-list"><b>Features</b></a> ·
  <a href="https://basicapp.docs.xihanfun.com/changelog"><b>Changelog</b></a>
</p>

<p><b>English</b> | <a href="./README_cn.md">简体中文</a></p>

</div>

XiHan.BasicApp is built on .NET + Vue. Multi-tenancy, RBAC + ABAC down to field level, approval workflows, form/report/print designers, codegen, chat and calls, AI assistants, plugins and OAuth2/OIDC come built in. It runs on PostgreSQL/MySQL/SQL Server and serves one API over HTTP, gRPC and MCP. It is a perfect fit for rapid development of projects of any size, small, medium or large. It is the base application of the XiHanFun open-source ecosystem.

## Preview

<table>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/theme-light-dark.png"><img src="./assets/preview/theme-light-dark.png" alt="Light and dark themes" /></a><br/><b>Light and dark themes</b></td>
    <td align="center" width="33%"><a href="./assets/preview/theme-colors.png"><img src="./assets/preview/theme-colors.png" alt="Dynamic color" /></a><br/><b>Dynamic color</b></td>
    <td align="center" width="33%"><a href="./assets/preview/preference-center.png"><img src="./assets/preview/preference-center.png" alt="Preference center" /></a><br/><b>Preference center</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/dashboard.png"><img src="./assets/preview/dashboard.png" alt="Dashboard" /></a><br/><b>Dashboard</b></td>
    <td align="center" width="33%"><a href="./assets/preview/schema-list.png"><img src="./assets/preview/schema-list.png" alt="Schema-driven lists" /></a><br/><b>Schema-driven lists</b></td>
    <td align="center" width="33%"><a href="./assets/preview/command-palette.png"><img src="./assets/preview/command-palette.png" alt="Command palette" /></a><br/><b>Command palette</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/control-center.png"><img src="./assets/preview/control-center.png" alt="Multi-tenant control center" /></a><br/><b>Multi-tenant control center</b></td>
    <td align="center" width="33%"><a href="./assets/preview/role-permissions.png"><img src="./assets/preview/role-permissions.png" alt="Role permissions" /></a><br/><b>Role permissions</b></td>
    <td align="center" width="33%"><a href="./assets/preview/chat.png"><img src="./assets/preview/chat.png" alt="Online chat" /></a><br/><b>Online chat</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/workflow-designer.png"><img src="./assets/preview/workflow-designer.png" alt="Workflow designer" /></a><br/><b>Workflow designer</b></td>
    <td align="center" width="33%"><a href="./assets/preview/form-designer.png"><img src="./assets/preview/form-designer.png" alt="Form designer" /></a><br/><b>Form designer</b></td>
    <td align="center" width="33%"><a href="./assets/preview/print-designer.png"><img src="./assets/preview/print-designer.png" alt="Print designer" /></a><br/><b>Print designer</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/report-designer.png"><img src="./assets/preview/report-designer.png" alt="Report designer" /></a><br/><b>Report designer</b></td>
    <td align="center" width="33%"><a href="./assets/preview/data-screen.png"><img src="./assets/preview/data-screen.png" alt="Data screens" /></a><br/><b>Data screens</b></td>
    <td align="center" width="33%"><a href="./assets/preview/code-generation.png"><img src="./assets/preview/code-generation.png" alt="Code generation" /></a><br/><b>Code generation</b></td>
  </tr>
</table>

More screenshots are on the [preview page](https://basicapp.docs.xihanfun.com/start/features) (Chinese).

## Features

| Area | Capabilities |
| --- | --- |
| Experience | Light and dark themes, Material You dynamic color, synced preferences, schema-driven lists, command palette, split view, small-screen layouts, 10 languages |
| Permissions and security | Server-side permission snapshots, field-level masking, role inheritance with separation of duties, time-limited delegation, guarded impersonation, an OAuth2 / OIDC server |
| Multi-tenancy | Column or per-tenant database isolation, edition gating and quotas, platform-managed operations |
| Auditing and operations | Access, operation, sign-in, exception, data change and permission change logs, end-to-end TraceId, field-level change history, reliable outbox delivery, asynchronous exports |
| Optional modules | Workbench, workflow and forms, print and report designers, data screens, code generation, chat, an AI knowledge base and plugins, each removable as a unit |
| Engineering | Business APIs are operations: one contract serves HTTP, gRPC and MCP, and the frontend client is generated from it; a single source of truth for menus, routes and permission codes, with structural tests guarding the architecture |

## Feature List

Grouped by the system menu; what you see depends on the account's permissions and the tenant's edition. The workbench, workflow, forms, printing, reports, code generation, chat, AI and plugins are optional modules that can each be switched off in the configuration.

### Workbench and Messages

| Feature | Description |
| --- | --- |
| Workbench | The first page after sign-in, built from widgets that each user can add, reorder and resize: daily metrics, charts and lists |
| My Inbox | Personal in-app messages, with mark as read, confirmation and links to business pages |
| Announcements | Publish to everyone, roles, departments or chosen users by in-app message, email, SMS and bot, with required confirmation, sign-in pop-ups and reminders for unread recipients |
| Message Templates | Maintain templates for email, SMS, in-app messages and bots in several languages; tenants can override the platform's templates |
| Email & SMS | See the delivery status, retry count and failure reason of every email and SMS, and resend them |
| Chat | Direct, group, department and AI assistant conversations with images, files, voice messages, forwarding and recall, plus voice calls, video calls and screen sharing |
| Chat Audit | Search messages, call records, attachments and conversation members |

### Workflow Center

| Feature | Description |
| --- | --- |
| Launch Center | Lists the workflows the current user may start, each submitted by filling in a form |
| Approval Center | To approve, approved, started by me and copied to me, with approve, reject, return, transfer, add or remove approvers, urge and delegate |
| Workflow Definitions | Design workflows by drag and drop with all-must-approve and sequential approval, conditions, parallel branches and timeouts; simulate, publish and version them |
| Workflow Instances | Track running status and fault reasons; retry, suspend, reassign or terminate |
| Form Templates | Design forms by drag and drop with validation, linkage rules, sub-tables and attachments, then bind them to a workflow |
| Approval Efficiency | Started and completed counts over a time range, with time spent per node and per approver |

### AI Center

| Feature | Description |
| --- | --- |
| AI Providers | Connect any model that speaks the OpenAI protocol: endpoint, key, chat model and embedding model, with a connection test |
| AI Assistants | Choose each assistant's model, prompt, knowledge base and tools; system data is always queried as the person asking |
| AI Prompts | Maintain the system prompts assistants use |
| AI Knowledge Base | Add text documents and build a vector index for assistants to search, with a page to try out retrieval |
| MCP Servers | Connect external MCP servers and approve their tools one by one for assistants to call |

### Integration Center

| Feature | Description |
| --- | --- |
| Email Configuration | Set the SMTP server and sender |
| SMS Configuration | Set keys, signatures and template mappings for Alibaba Cloud and Tencent Cloud SMS |
| Bot Configuration | Connect DingTalk, Feishu and WeCom group bots |
| Telegram Bots | Manage bot tokens, administrators, broadcast groups and allowed commands |
| Telegram Chat Bindings | Link a group to a customer with a binding code, so that commands in the group know which customer they serve |
| Telegram Relay | Forward messages between two groups by rule and bring the replies back |
| Application Management | Act as an OAuth 2.0 / OIDC server for single sign-on from other systems, and manage the connected applications and signing keys |
| API Credentials | Manage credentials for the signed API: enable, disable and set call quotas |
| Inbound Webhooks | See the original payload, signature check and failure reason of third-party callbacks, and replay them |
| Webhook Subscriptions | Choose which system events to push and where; every push is signed |
| Webhook Deliveries | See the response and failure reason of each push, and push again |
| Open API Logs | Calls made by external systems through the signed API, including why signature checks failed |

### Tenant Management

| Feature | Description |
| --- | --- |
| Tenants | Open tenants and initialize their administrators; set edition, expiry, seat and storage limits; choose a shared or dedicated database |
| Editions | Set the permissions, seats, storage and displayed price of each edition |
| My Subscription | Tenants see their current edition, expiry date, and seat and storage usage |

### Access Control

| Feature | Description |
| --- | --- |
| Departments | Maintain companies, departments and teams as a tree with leaders and members, used for data scopes and choosing approvers |
| Positions | Maintain positions, used for user assignments and choosing approvers |
| Users | Maintain accounts and assign roles, departments and positions, with direct grants, data scopes, password reset, locking, bulk import and impersonation |
| Sub-accounts | The main account of an external party opens accounts for colleagues, never with more permissions than its own |
| External Parties | Register outside companies such as customers and suppliers, and attach their sign-in accounts |
| Roles | Assign permissions, members and data scopes, with role inheritance, explicit denials and validity periods |
| Permissions | Browse every permission code and whether it applies to the platform, tenants or both |
| Access Requests | Request a role or permission through approval, or delegate your own permissions to someone for a limited time |
| Access Policies | Deny, allow or rate-limit requests by IP, location, time, role and more, with a log-only mode to try a policy first |
| Constraint Rules | Static and dynamic separation of duties, mutually exclusive permissions, member limits and conditions for assigning roles |
| Field Security | Make fields read-only, masked or hidden by role, user or department |
| Menus | Adjust directories, titles, icons, order and visibility, and add external links and embedded pages |
| Step-up Rules | Choose which operations require verifying identity again |

### System Settings

| Feature | Description |
| --- | --- |
| Configuration | Maintain system parameters that take effect on save; sensitive values are encrypted, and tenants can override some of them |
| Dictionaries | Maintain categories such as dropdown options, with nested items that can be enabled or disabled |
| Numbering | Set the prefix, date format, serial length and reset cycle of document numbers, and see the numbers issued |
| Site Settings | Set the system name, logo, sign-in page text, copyright and ICP filing number; tenants can have their own branding |

### System Services and Monitoring

| Feature | Description |
| --- | --- |
| Job Scheduling | Enable, disable and run scheduled jobs, change their schedules, read execution logs and add HTTP call jobs |
| Cache Management | View, edit and delete cache entries by namespace |
| Version Management | See the schema version and upgrade status of the platform and tenant databases, preview changes and retry upgrades |
| Upgrade Records | See the script, duration and result of every schema upgrade step |
| Plugins | Install, enable, disable, upgrade and uninstall plugins, checking signatures and approving the grants they ask for |
| Server Monitor | CPU, memory, disk and network, plus the health of dependencies such as the database, Redis and file storage |
| Online Users | See the device, IP and location of each session, and force sign-out |

### System Logs

| Feature | Description |
| --- | --- |
| Sign-in Logs | Sign-ins, sign-outs and token refreshes, including failed attempts |
| Access Logs | Every API call, including rejected requests |
| Operation Logs | Operations that need auditing, such as creating, updating and deleting |
| Exception Logs | Application exceptions with stack traces |
| Data Change Logs | Created, updated and deleted data, with field values before and after |
| Permission Change Logs | Changes to role, user and edition grants |
| Condition Hit Logs | Requests matched by access policies and permission conditions |
| Outbound Call Logs | URL, status code, duration and body summary of calls to external APIs |
| Log Trace | All logs of a trace ID, user, session or client address, on one timeline |

### Files and Printing

| Feature | Description |
| --- | --- |
| File Management | Upload, preview, download, archive and delete files, with instant upload, chunked upload and resume; type, content and size are checked on upload |
| Storage Configuration | Local directory, AWS S3, MinIO, Alibaba Cloud OSS and Tencent Cloud COS, with a switchable default |
| Export Center | Follow background export tasks and download the resulting CSV and Excel files |
| Print Templates | Design documents, labels and barcodes by drag and drop; print from the browser or directly through a local client |

### Reports and Development

| Feature | Description |
| --- | --- |
| Report Designer | Design detail tables, grouped reports, pivot tables and dashboards by drag and drop; preview, publish and restore earlier versions |
| Report Center | Browse published reports by category and export them to Excel |
| Data Screens | Show published dashboards full screen, refreshed at a set interval |
| Code Generation | Import a table and generate backend APIs, permission codes, menus, translations and frontend pages; preview, download or write them straight into the project |

### General

| Feature | Description |
| --- | --- |
| Sign-in Methods | Password, email and SMS codes, passkeys, and WeChat, WeCom, DingTalk, Feishu, QQ, GitHub, Gitee, GitLab, Google and Microsoft accounts, with optional self-registration |
| Account Security | Two-factor authentication (authenticator app, email, SMS and recovery codes), trusted devices, CAPTCHA, password rules, lockout after repeated failures, sign-in IP allowlists, screen lock and unusual location alerts |
| Profile | Personal details, security settings, signed-in devices, linked accounts, notification preferences, my tenants and open API credentials |
| Import and Export | Import list data in bulk, download the failed rows to fix and retry, and export large data sets in the background |
| Preferences | Theme color, light and dark mode, layout, corner radius, density and font size, synced to the account's other devices |
| Languages | The interface, menus, errors and notifications come in 10 languages |
| Real-time Push | Notifications, forced sign-outs and task progress reach open pages at once; uploads, exports and similar tasks show their progress in the Dynamic Island at the top |
| API Docs | Generated OpenAPI documentation with the parameters, responses and required permissions of every API |
| Deployment and Upgrades | Docker deployment and multiple instances, with the database schema upgraded automatically at startup |

See the [documentation site](https://basicapp.docs.xihanfun.com) (Chinese) for how to use each feature.

## Architecture

The frontend and backend are each split into three aligned layers: the app layer holds pages and the host, the kernel layer holds platform capabilities, and the base layer is the in-house XiHan.UI and XiHan.Framework. The backend is made of capability packages that may only depend downwards by tier; the frontend's requests, types and permission codes are generated from the contract the backend exports, and menus and routes come from the pages the backend registers.

<p align="center"><a href="./assets/architecture.png"><img src="./assets/architecture.png" alt="XiHan.BasicApp architecture" /></a></p>

| Layer | Frontend | Backend |
| --- | --- | --- |
| Application | Pages and entry points | Host and optional modules |
| Kernel | Layouts, routing, requests and state | Identity, permissions, tenancy, auditing and messaging |
| Foundation | [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) |

See the [overview](https://basicapp.docs.xihanfun.com/start/concepts) for what each package does and the dependency rules.

## Tech Stack

### Frontend

| Area | Technology |
| --- | --- |
| Core | Vue, TypeScript, Vite |
| Components and styles | [XiHan.UI](https://github.com/XiHanFun/XiHan.UI), Tailwind CSS, Iconify icons |
| State, routing and i18n | Pinia, Vue Router, Vue I18n |
| API and real-time | A request client generated from the OpenAPI contract, SignalR |
| Visual designers | In-house workflow, form, report and print designers |
| Content editing | Tiptap (rich text), md-editor-v3 (Markdown), Monaco Editor (code) |
| Tooling and tests | pnpm, ESLint, Oxlint, Stylelint, Vitest, Playwright |

### Backend

| Area | Technology |
| --- | --- |
| Core | .NET 10, ASP.NET Core, [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) |
| Data access | SqlSugar on PostgreSQL, MySQL or SQL Server |
| API protocols | HTTP, gRPC and MCP, with an OpenAPI contract and Scalar API docs |
| Authentication and security | JWT, OAuth 2.0 / OIDC, WebAuthn passkeys, TOTP two-factor authentication |
| Caching and messaging | No external components needed by default; Redis and RabbitMQ are optional, and events go through a transactional outbox |
| Real-time | SignalR, synchronized through Redis across instances |
| Job scheduling | The scheduler built into XiHan.Framework, with cron and fixed intervals; each trigger runs once across instances |
| File storage | Local directory, AWS S3, MinIO, Alibaba Cloud OSS, Tencent Cloud COS |
| AI | Models that speak the OpenAI protocol, an MCP client, the Qdrant vector database |
| Templates and email | Scriban, MailKit |
| Configuration and monitoring | Health checks, with optional Nacos configuration center and OpenTelemetry |
| Tests | xUnit |

## Getting Started

Clone the repository, then pick one way to start it: Visual Studio or VS Code to change and debug the code, or Docker to just see it running, with no need to install .NET or Node.js.

```bash
git clone https://github.com/XiHanFun/XiHan.BasicApp.git
cd XiHan.BasicApp
```

### Start with Visual Studio / VS Code

You need the .NET 10 SDK, Node.js 24+, pnpm 11+ and PostgreSQL 14+. The backend references [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) as NuGet packages, so a fresh clone builds on its own.

**1. Configure the database**

Open `backend/src/XiHan.BasicApp.Host/appsettings.Development.json` and, under `Bindings`, point `db` at your PostgreSQL. Without Redis, delete the `cache` and `queue` entries. You do not need to create the database first: the first start creates it, builds the tables and writes the initial data.

**2. Start the backend** (either one)

- **Visual Studio**: open `backend/XiHan.BasicApp.slnx`, set `XiHan.BasicApp.Host` as the startup project, choose the `Development` launch profile and press F5.
- **VS Code**: open the repository root and run this in the terminal:

  ```bash
  dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
  ```

**3. Start the frontend**

Open the repository root in VS Code, keep the backend running, and run this in another terminal:

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm dev
```

**4. Sign in**

Open `http://localhost:9100`, leave the tenant empty, and sign in as `superadmin` with the password `SuperAdmin@123`. The backend API runs at `http://localhost:9710`, with API docs at `http://localhost:9710/scalar`.

See the [quick start guide](https://basicapp.docs.xihanfun.com/start/quick-start) (Chinese) for what to expect at each step and common errors, and the [backend](./backend/README.md) and [frontend](./frontend/README.md) engineering notes for project layout and commands.

### Start with Docker

You need Docker and Docker Compose. PostgreSQL starts along with the rest, so there is nothing else to prepare.

```bash
cp .env.example .env
docker compose up -d --build
```

The schema upgrade and seed run first, then the backend starts. When it is ready, open `http://localhost:8080`, leave the tenant empty, and sign in as `superadmin` with the `SUPERADMIN_PASSWORD` from `.env` (default `SuperAdmin@123`); change it at first sign-in. The backend API runs at `http://localhost:9710`.

For a real deployment, first replace every password and secret in `.env` with random values; see [Docker Compose](https://basicapp.docs.xihanfun.com/engineering/docker) and [Deployment](https://basicapp.docs.xihanfun.com/engineering/deploy) for the rest.

## Ecosystem

| Project | Description |
| --- | --- |
| [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) | A microkernel .NET framework |
| [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | A framework-agnostic headless UI library |

## Documentation

| Destination | Contents |
| --- | --- |
| [Documentation site](https://basicapp.docs.xihanfun.com) | Guides and topic docs |
| [Live demo](https://basicapp.xihanfun.com) | Try it online |
| [Backend notes](./backend/README.md) | Capability package tiers, projects and local development |
| [Frontend notes](./frontend/README.md) | Stack, layout and local development |
| [Changelog](https://basicapp.docs.xihanfun.com/changelog) | Release notes and upgrade advisories |

Ask an AI: [Zread](https://zread.ai/XiHanFun/XiHan.BasicApp) · [DeepWiki](https://deepwiki.com/XiHanFun/XiHan.BasicApp)

## Contributing

[Issues](https://github.com/XiHanFun/XiHan.BasicApp/issues) and pull requests are welcome; see the [contributing guide](https://docs.xihanfun.com/cosmos/contributing). Community: QQ group [749791256](https://qm.qq.com/q/VS40ld0zKs). Support the project: [sponsorship page](https://docs.xihanfun.com/cosmos/sponsor).

## License

[MIT](./LICENSE) © 2021-Present XiHanFun and contributors. The XiHan.BasicApp logo, name, interface design and original visual expression belong to the author.
