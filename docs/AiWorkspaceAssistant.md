# AI Workspace Assistant

The authenticated AI Workspace Assistant persists conversations in `AiChatSessions` and `AiChatMessages`. Session and message endpoints scope every read/write to the signed-in user; messages retain action summaries and uploaded file names.

## Gemini configuration

Configure `Gemini:ApiKey` in User Secrets or the deployment secret store. `Gemini:Model` is optional and defaults to `gemini-3.5-flash-lite`; temporary HTTP 503/429 responses are retried and the planner falls back to `gemini-2.5-pro`.

The planner supplies only workspaces, teams, projects, boards, columns, tasks, and members accessible to the current user. Gemini can return a typed `execute_workspace_action` function call for explicit create, add, or task-update requests. The server validates existing project, board, task, and assignee references and executes the provisioner action transactionally; a generated action is never accepted directly from the browser.

## Attachments and privacy

Each message accepts up to six files, at most 15 MB each: raster images, PDF, CSV, TXT, Markdown, JSON, or DOCX. DOCX and text formats are extracted for analysis; images and PDFs use Gemini inline data for small messages and the Gemini Files API for larger uploads. Only filenames are persisted in chat history; file bytes are not stored by TaskFlow. Files uploaded through Gemini's Files API are subject to Google's temporary file retention policy.

Chat history is stored in the application database and retained until removed with its owning account/session. Apply database migrations during deployment. Protect access to the database and Gemini API key according to the deployment's security and retention requirements.
