# AI Workspace Assistant

The authenticated AI Workspace Assistant lives in `AiBuilderController` and persists every conversation in `AiChatSessions` and `AiChatMessages`. Session and message reads/writes are scoped to the signed-in user; assistant replies retain executed-action summaries and uploaded file names.

## Endpoints

| Method | Endpoint | Purpose |
| :--- | :--- | :--- |
| `GET` | `/AiBuilder` (`?sessionId=`) | Assistant page |
| `GET` | `/AiBuilder/GetSessions` | Up to 50 sessions for the current user |
| `GET` | `/AiBuilder/GetSessionMessages?sessionId=` | Ordered messages of an owned session |
| `POST` | `/AiBuilder/DeleteSession` | Deletes an owned session and its messages |
| `POST` | `/AiBuilder/SendMessage` | Sends a message plus optional attachments |

`SendMessage` is a multipart POST (`sessionId?`, `message?`, `attachments?`) with a 100 MB request limit. Creating a new session requires a message or at least one attachment.

## Gemini configuration

Configure `Gemini:ApiKey` in User Secrets or the deployment secret store. `Gemini:Model` is optional and defaults to `gemini-3.5-flash-lite`; temporary HTTP 503/429 responses are retried and the planner falls back to `gemini-2.5-pro`. A missing API key makes `SendMessage` return `503` with an error payload instead of calling Gemini.

The planner supplies only workspaces, teams, projects, boards, columns, tasks, and members accessible to the current user. Gemini can return a typed `execute_workspace_action` function call for explicit create, add, or task-update requests. Supported action types are:

- `CreateWorkspaceAndProject`
- `AddToExistingProject`
- `UpdateOrMoveTasks`

The server validates existing project, board, task, and assignee references and executes the provisioner action transactionally; a generated action is never accepted directly from the browser. For task updates, Gemini must copy the exact task GUID from the supplied context.

## Attachments and privacy

Each message accepts up to six files, at most 15 MB each, and a 100 MB total request: raster images (PNG/JPEG/GIF/WebP/BMP), PDF, CSV, TXT, Markdown, JSON, or DOCX. DOCX and text formats are extracted for analysis; images and PDFs use Gemini inline data when combined binary size is 8 MB or less, and the Gemini Files API above that threshold.

Only file **names** are persisted in `AiChatMessages.AttachmentsJson`; file bytes are not stored by TaskFlow. Files uploaded through Gemini's Files API are subject to Google's temporary file retention policy.

## Data retention

Chat history is stored in the application database and retained until the owning session or account is removed. "Delete session" removes the session and all of its messages. Apply database migrations during deployment and protect access to the database and the Gemini API key according to the deployment's security and retention requirements.
