# TaskFlow — API, Routes & Endpoint Reference

This document describes the HTTP surface of **TaskFlow.Web** as currently implemented: ASP.NET Core MVC controllers, Razor views, the Gemini-powered AI assistant, and the SignalR notification hub.

TaskFlow is a server-rendered MVC application. Most endpoints return HTML views or redirects; only the AI assistant, the Kanban drag-and-drop endpoint, and a few small helpers return JSON.

---

## 1. Conventions

| Item | Current behaviour |
| :--- | :--- |
| Primary key type | `Guid` (all domain entities; ASP.NET Identity keeps its own `string` user id) |
| Default route | `{controller=Home}/{action=Index}/{id?}` (`Program.cs`) |
| Authentication | ASP.NET Core Identity cookie (`/Account/Login`, `/Home/AccessDenied`) |
| Authorization | Every controller is `[Authorize]` except `AccountController` (`[AllowAnonymous]` on Register/Login) and the public pages of `HomeController` |
| Anti-forgery | Every state-changing `POST` is `[ValidateAntiForgeryToken]`; send the hidden `__RequestVerificationToken` field or the `RequestVerificationToken` header |
| Failure responses | `Challenge()` → 302 to login; `Forbid()` → `/Home/AccessDenied` (403); missing rows → 404; permission/validation errors → redirect with `TempData["Error"]` |
| Formats | Form-encoded (`application/x-www-form-urlencoded`) or multipart for uploads. JSON is used only where stated |
| Base URL (local) | `http://localhost:5226` (see `Properties/launchSettings.json`) |

A typical POST body looks like:

```http
POST /Workspace/Create HTTP/1.1
Content-Type: application/x-www-form-urlencoded

__RequestVerificationToken=...&Name=Product+Team&Description=Delivery+workspace
```

---

## 2. Authentication — `AccountController`

| Method | Endpoint | Access | Parameters | Result |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/Account/Register` | Anonymous | `returnUrl?` | Registration view (redirects signed-in users to `/Home/Index`) |
| `POST` | `/Account/Register` | Anonymous | `FirstName`, `LastName`, `Email`, `Password` (min 8), `ConfirmPassword`, `returnUrl?` | Signs the user in and redirects to `returnUrl` or the home page |
| `GET` | `/Account/Login` | Anonymous | `returnUrl?` | Login view |
| `POST` | `/Account/Login` | Anonymous | `Email`, `Password`, `RememberMe`, `ReturnUrl?` | Cookie sign-in; a local `returnUrl` is honoured, otherwise `/Home/Index` |
| `POST` | `/Account/Logout` | Authenticated | — | Signs out and redirects to the home page |

Password policy (`Program.cs`): minimum 8 characters, at least one digit, one lowercase and one uppercase letter; non-alphanumeric characters are optional. Lockout after 5 failed attempts for 5 minutes.

---

## 3. Workspaces — `WorkspaceController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Workspace` or `/Workspace/Index` | `browse?` (optional discovery flag) | Workspace list view for the signed-in user |
| `GET` | `/Workspace/Create` | — | Create form |
| `POST` | `/Workspace/Create` | `Name` (≤150, required), `Description?` (≤1000) | Creates the workspace; creator becomes **Owner** |
| `GET` | `/Workspace/Details/{id}` | route `id` | Workspace dashboard: teams, projects, members |
| `POST` | `/Workspace/AddMember` | `WorkspaceId`, `Email`, `Role` (`Owner/Admin/Member/Viewer`) | Sends a unified invitation (target account must already exist) |
| `POST` | `/Workspace/UpdateMemberRole` | `WorkspaceId`, `MembershipId`, `Role` | Changes an existing member's role |
| `POST` | `/Workspace/DeactivateMember` | `WorkspaceId`, `MembershipId` (see `DeactivateWorkspaceMemberViewModel`) | Deactivates the membership (keeps history) |
| `GET` | `/Workspace/Edit/{id}` | route `id` | Edit form |
| `POST` | `/Workspace/Edit/{id}` | `Id`, `Name`, `Description?` | Updates the workspace |
| `POST` | `/Workspace/Archive/{id}` | route `id` | Archives the workspace |
| `POST` | `/Workspace/Unarchive/{id}` | route `id` | Restores the workspace |
| `GET` | `/Workspace/Archived` | — | Archived workspace list |

### Workspace permission rules

| Action | Who |
| :--- | :--- |
| Read / open | Active workspace member; Owners/Admins can open everything |
| Edit workspace name/description | Owner, Admin |
| Archive / unarchive | Owner only |
| Add or change members | Owner may assign Admin/Member/Viewer; Admin may assign Member/Viewer; nobody may assign Owner |
| Manage an existing member | Only roles the actor is allowed to hand out, so an Admin cannot modify another Admin or the Owner |

---

## 4. Teams — `TeamController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Team` or `/Team/Index` | `workspaceId` | Teams visible in the workspace |
| `GET` | `/Team/Create` | `workspaceId` | Create form |
| `POST` | `/Team/Create` | route/`workspaceId` + `Name` (≤150), `Description?`, `IsPrivate` | Creates the team |
| `GET` | `/Team/Details/{id}` | route `id`, `workspaceId?` | Team details |
| `POST` | `/Team/AddMember` | `TeamId`, `Email`, `Role` (`Lead/Member/Viewer`) | Sends a team invitation |
| `POST` | `/Team/UpdateMemberRole` | `TeamId`, `MembershipId`, `Role` | Changes a team role |
| `POST` | `/Team/DeactivateMember` | `TeamId`, `MembershipId` | Deactivates the team membership |
| `GET` | `/Team/Edit/{id}` | route `id` | Edit form |
| `POST` | `/Team/Edit/{id}` | `Id`, `Name`, `Description?`, `IsPrivate` | Updates the team |
| `POST` | `/Team/Archive/{id}` | route `id`, `workspaceId` | Archives the team |
| `POST` | `/Team/Unarchive/{id}` | route `id`, `workspaceId` | Restores the team |
| `GET` | `/Team/Archived` | `workspaceId` | Archived teams |

### Team visibility and permissions

- **Standard** teams are visible to every active member of the workspace.
- **Private** teams are visible only to Workspace Owners/Admins and the team's own active members.
- Edit name/description: Workspace Owner/Admin, or the Team Lead.
- Archive/unarchive: Workspace Owner/Admin.
- Manage members: Workspace Owner/Admin (can assign Lead/Member/Viewer) or a Team Lead (can assign Member/Viewer and cannot modify another Lead).

---

## 5. Invitations — `InvitationController`

One `WorkspaceInvitation` entity serves workspace, team and project invitations. Invitations are in-app notifications with a secure token hash; emails are not sent by the application.

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Invitation` | — | Lists the current user's pending/accepted/declined invitations |
| `POST` | `/Invitation/Accept/{id}` | route `id`, `returnUrl?` | Accepts the invitation and creates the matching membership |
| `POST` | `/Invitation/Decline/{id}` | route `id`, `returnUrl?` | Declines the invitation |
| `POST` | `/Invitation/Cancel/{id}` | route `id`, `returnUrl?` | Inviter cancels a pending invitation |
| `POST` | `/Invitation/Resend/{id}` | route `id`, `returnUrl?` | Re-notifies the invitee and extends expiry by 7 days |

Rules:

- Only an existing registered account can be invited (lookup by normalized email).
- Status values: `Pending`, `Accepted`, `Revoked`, `Expired`, `Declined`, `Cancelled`.
- Default expiry: **7 days** (`InvitationDefaults.ExpiryDays`). Expired rows are marked by the reminder worker and on read.
- Resource types: `Workspace`, `Team`, `Project` (`InvitationResourceType`).

---

## 6. Projects — `ProjectController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Project/MyProjects` | `workspaceId?` | Projects the user can read |
| `GET` | `/Project/ArchivedProjects` | `workspaceId?` | Archived projects |
| `GET` | `/Project` or `/Project/Index` | `teamId`, `workspaceId?` | Projects of a team |
| `GET` | `/Project/Create` | `teamId`, `workspaceId?` | Create form |
| `POST` | `/Project/Create` | `Name` (≤200), `Description?` (≤2000), `IsPrivate`, `teamId`, `workspaceId?` | Creates the project (and its default board) |
| `GET` | `/Project/Details/{id}` | route `id`, `teamId?` | Project dashboard |
| `POST` | `/Project/AddMember` | `ProjectId`, `Email`, `Role` (`Manager/Member/Viewer`) | Sends a project invitation |
| `POST` | `/Project/UpdateMemberRole` | `ProjectId`, `MembershipId`, `Role` | Changes a project role |
| `POST` | `/Project/DeactivateMember` | `ProjectId`, `MembershipId` | Deactivates the project membership |
| `GET` | `/Project/Edit/{id}` | route `id` | Edit form |
| `POST` | `/Project/Edit/{id}` | `Id`, `Name`, `Description?`, `StartDate?`, `EndDate?`, `IsPrivate` | Updates the project (end date must not precede start date) |
| `POST` | `/Project/UpdateStatus/{id}` | `status` (`Planned/Active/OnHold/Completed/Cancelled`) | Changes project status |
| `POST` | `/Project/Archive/{id}` | `id`, `teamId`, `workspaceId` | Archives the project |
| `POST` | `/Project/Unarchive/{id}` | `id`, `teamId`, `workspaceId` | Restores the project |
| `GET` | `/Project/Archived` | `teamId`, `workspaceId?` | Archived projects of a team |

### Project access rules

- **Read:** active Workspace Owner/Admin, an active project member, or (for standard content) any active workspace member. Private projects and projects in private teams stay hidden unless the user is on the team or project.
- **Write (boards, tasks, comments, time):** Workspace Owner/Admin or an active project Manager/Member. A Workspace Viewer is always read-only.
- **Manage (project settings, members, archive):** Workspace Owner/Admin or an active project Manager.
- Project, team and workspace must all be unarchived for access.

---

## 7. Boards & Columns — `BoardController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Board` or `/Board/Index` | `projectId`, `teamId?` | Board list for a project |
| `GET` | `/Board/Create` | `projectId`, `teamId?` | Create form |
| `POST` | `/Board/Create` | `ProjectId`, `Name` (≤150), `Description?` (≤1000), `IsDefault`, `TeamId?` | Creates a board with default columns |
| `GET` | `/Board/Details/{id}` | route `id`, `projectId?` | Kanban view (columns, tasks, labels, members) |
| `GET` | `/Board/Edit/{id}` | route `id` | Edit form |
| `POST` | `/Board/Edit/{id}` | `Id`, `Name`, `Description?` | Updates the board |
| `POST` | `/Board/Archive/{id}` | `id`, `projectId`, `teamId?` | Archives the board |
| `POST` | `/Board/Unarchive/{id}` | `id`, `projectId`, `teamId?` | Restores the board |
| `GET` | `/Board/Archived` | `projectId`, `teamId?` | Archived boards |
| `POST` | `/Board/CreateColumn` | `BoardId`, `Name` (≤100), `Description?` (≤500), `WipLimit?` (≥1), `IsCompleted` | Adds a column |
| `POST` | `/Board/UpdateColumn` | `ColumnId`, `BoardId`, `Name`, `Description?`, `WipLimit?`, `IsCompleted` | Updates a column |
| `POST` | `/Board/ReorderColumns` | `boardId`, `orderedColumnIds` (repeated form value) | Persists column order |
| `POST` | `/Board/ArchiveColumn` | `boardId`, `columnId` | Archives a column |
| `POST` | `/Board/UnarchiveColumn` | `boardId`, `columnId` | Restores a column |
| `GET` | `/Board/ArchivedTasks` | `boardId`, `boardColumnId?` | Archived tasks of a board/column |
| `POST` | `/Board/RestoreTask` | `id`, `boardId`, `boardColumnId?` | Restores an archived task |
| `POST` | `/Board/UpdateTaskAssignees` | `boardId`, `taskId`, repeated `selectedUserIds` | Replaces the assignee set from the board view |
| `POST` | `/Board/MoveTask` | JSON body (below) | Drag-and-drop move; **returns JSON** |

### `POST /Board/MoveTask` (JSON)

```json
{ "taskId": "3f1c2b7e-...", "targetColumnId": "8a54d0c1-...", "targetIndex": 2 }
```

- Request model: `MoveTaskRequest(Guid TaskId, Guid TargetColumnId, int TargetIndex)`.
- Success: `200 OK` with `{ "success": true }`.
- Validation/permission failure: `400 Bad Request` with `{ "error": "..." }`.
- Rejected when the column belongs to another board, the WIP limit would be exceeded, the task is archived, or the caller cannot write to the project.

---

## 8. Tasks — `TaskController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Task?boardColumnId={id}` | `boardColumnId` | Tasks in a column |
| `GET` | `/Task/Details/{id}` | `id`, `commentPage=1`, `modal=false` | Full task view; `modal=true` returns the partial used by the board drawer |
| `GET` | `/Task/Create` | `boardColumnId?`, `projectId?` | Create form |
| `POST` | `/Task/Create` | `BoardColumnId`, `Title` (≤200), `Description?` (≤5000), `Priority`, `StartDate?`, `DueDate?`, `EstimatedMinutes?` | Creates the task (redirects to column or board) |
| `GET` | `/Task/Edit/{id}` | route `id` | Edit form |
| `POST` | `/Task/Edit` | `Id`, `BoardColumnId`, `Title`, `Description?`, `Priority`, `StartDate?`, `DueDate?`, `EstimatedMinutes?`, `RowVersionBase64?` | Updates the task; stale `RowVersion` is rejected |
| `POST` | `/Task/Archive/{id}` | route `id` | Archives (soft-deletes) the task |
| `POST` | `/Task/Delete/{id}` | route `id` | Deletes the task |
| `POST` | `/Task/UpdateAssignees` | `TaskId`, repeated `SelectedUserIds` | Replaces assignees; ineligible users are rejected |

`TaskPriority`: `Low`, `Medium` (default), `High`, `Critical`.

---

## 9. Task sub-resources

### 9.1 Comments — `TaskCommentController`

| Method | Endpoint | Parameters | Notes |
| :--- | :--- | :--- | :--- |
| `POST` | `/TaskComment/Add` | `taskId`, `content`, `parentCommentId?` | Supports threaded replies; `@mentions` create notifications |
| `POST` | `/TaskComment/Edit` | `taskId`, `commentId`, `content` | Author-only edit |
| `POST` | `/TaskComment/Delete` | `taskId`, `commentId` | Soft delete (`IsDeleted`, `DeletedAt`, `DeletedByUserId`) |

### 9.2 Checklists — `TaskChecklistController`

| Method | Endpoint | Parameters |
| :--- | :--- | :--- |
| `POST` | `/TaskChecklist/Add` | `taskId`, `title` |
| `POST` | `/TaskChecklist/Rename` | `taskId`, `itemId`, `title` |
| `POST` | `/TaskChecklist/Toggle` | `taskId`, `itemId` |
| `POST` | `/TaskChecklist/Remove` | `taskId`, `itemId` |
| `POST` | `/TaskChecklist/Move` | `taskId`, `itemId`, `direction` (−1 up / +1 down) |

### 9.3 Subtasks — `TaskSubtaskController`

| Method | Endpoint | Parameters |
| :--- | :--- | :--- |
| `POST` | `/TaskSubtask/Add` | `taskId`, `title`, `description?`, `dueDate?` |
| `POST` | `/TaskSubtask/Edit` | `taskId`, `subtaskId`, `title`, `description?`, `dueDate?` |
| `POST` | `/TaskSubtask/Toggle` | `taskId`, `subtaskId` |
| `POST` | `/TaskSubtask/Remove` | `taskId`, `subtaskId` |
| `POST` | `/TaskSubtask/Move` | `taskId`, `subtaskId`, `direction` |

### 9.4 Labels — `TaskLabelController`

| Method | Endpoint | Parameters | Notes |
| :--- | :--- | :--- | :--- |
| `POST` | `/TaskLabel/Set` | `taskId`, repeated `labelIds` | Replaces the whole label set on the task |
| `POST` | `/TaskLabel/Create` | `taskId`, `name`, `description?`, `color` | Creates a workspace label and attaches it |
| `POST` | `/TaskLabel/Update` | `taskId`, `labelId`, `name`, `description?`, `color` | Updates the label |
| `POST` | `/TaskLabel/Delete` | `taskId`, `labelId` | Deletes the label |

### 9.5 Time tracking — `TaskTimeController`

| Method | Endpoint | Parameters | Notes |
| :--- | :--- | :--- | :--- |
| `POST` | `/TaskTime/Start` | `taskId` | Starts a timer for the current user |
| `POST` | `/TaskTime/Pause` | `taskId` | Pauses the running timer |
| `POST` | `/TaskTime/Resume` | `taskId` | Resumes the paused timer |
| `POST` | `/TaskTime/Stop` | `taskId` | Stops the timer and writes a `TimeEntry` |
| `POST` | `/TaskTime/AddEntry` | `taskId`, `date`, `durationMinutes`, `description?` | Manual entry |
| `POST` | `/TaskTime/EditEntry` | `taskId`, `entryId`, `date`, `durationMinutes`, `description?` | Edits a manual entry |
| `POST` | `/TaskTime/DeleteEntry` | `taskId`, `entryId` | Deletes an entry |

All time actions redirect to `/Task/Details/{taskId}#time`.

### 9.6 Duplication — `TaskDuplicateController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `POST` | `/TaskDuplicate/Duplicate` | `taskId` | Duplicates the task (labels, checklist, subtasks, assignees) and redirects to the copy |

---

## 10. Task search & saved filters

### 10.1 Search — `TaskListController`

`GET /TaskList` accepts the following query string:

| Parameter | Type | Meaning |
| :--- | :--- | :--- |
| `projectId` | `Guid` (required) | Project to search |
| `text` | `string?` | Title/description search |
| `assignee` | `AssigneeMode` | Assignee filter mode |
| `assigneeUserId` | `string?` | Specific assignee |
| `priority` | `TaskPriority?` | `Low/Medium/High/Critical` |
| `labelId` | `Guid?` | Label filter |
| `due` | `DueFilter` | Due-date bucket |
| `state` | `StateFilter` | Open/completed/archived state |
| `columnId` | `Guid?` | Board column |
| `sort` | `TaskSort` | Sort field |
| `desc` | `bool` | Descending order |
| `savedId` | `Guid?` | Apply a saved filter |
| `noDefault` | `bool` | Do not apply the default saved filter when no filters are supplied |
| `page` | `int` (default 1) | Page number |
| `boardId` | `Guid?` | Restrict to a board |

### 10.2 Saved filters — `SavedFilterController`

| Method | Endpoint | Parameters | Notes |
| :--- | :--- | :--- | :--- |
| `POST` | `/SavedFilter/Save` | `projectId`, `name`, `makeDefault`, `text?`, `assignee`, `assigneeUserId?`, `priority?`, `labelId?`, `due`, `state`, `columnId?`, `sort`, `desc` | Creates/updates the current user's filter |
| `POST` | `/SavedFilter/SetDefault` | `projectId`, `filterId`, `isDefault` | Marks one filter as the project default |
| `POST` | `/SavedFilter/Delete` | `projectId`, `filterId` | Deletes the filter |

Saved filters are private per user (`SavedFilter.UserId`) and store their criteria in `FilterDefinitionJson`.

---

## 11. Dashboard & reports — `DashboardController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Dashboard` | — | Personal dashboard: open/overdue/due-today/due-this-week/completed counts, my tasks, project progress, unread notifications |
| `GET` | `/Dashboard/ProjectReport/{id}` | route `id` | Project report: totals, completed/open, overdue, completion percentage, per-column and per-priority breakdown, time tracked |

---

## 12. Activity, notifications & notes

### 12.1 Activity — `ActivityController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Activity/Workspace/{id}` | route `id` | Paginated workspace activity feed |
| `GET` | `/Activity/Project/{id}` | route `id` | Paginated project activity feed |

`ActivityLog` records `EntityType`, `EntityId`, `ActionType` (`Created/Updated/Deleted/Archived/Restored/Assigned/Commented/Moved/Completed`), old/new values, IP address and user agent.

### 12.2 Notifications — `NotificationController`

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Notification` | — | Latest 100 notifications and unread count |
| `GET` | `/Notification/Open/{id}` | route `id` | Marks read and redirects to the notification's `ActionUrl` |
| `POST` | `/Notification/MarkRead/{id}` | route `id` | Marks one as read |
| `POST` | `/Notification/MarkAllRead` | — | Marks all as read |

Notification types cover assignment, mentions, comments/replies, due dates, task/project/workspace/team lifecycle, role changes, and the unified invitation workflow (`NotificationType`, values 1–35).

### 12.3 Personal notes — `NoteController`

Notes are private: the owner id always comes from the authenticated user, never from the request.

| Method | Endpoint | Parameters | Result |
| :--- | :--- | :--- | :--- |
| `GET` | `/Note` | `search?`, `category?`, `archived=false` | Notes page |
| `GET` | `/Note/Board` | `search?`, `category?`, `archived=false` | `_NotesBoard` partial |
| `GET` | `/Note/Get/{id}` | route `id` | **JSON** `{ id, title, content, color, category, isPinned, isArchived }`; another user's note → 404 |
| `POST` | `/Note/Save` | `id?`, `title`, `content`, `color?`, `category?`, `pinned?` | Creates when `id` is empty, otherwise updates |
| `POST` | `/Note/Pin` | `id`, `pinned=true` | Pin/unpin |
| `POST` | `/Note/Archive` | `id`, `archived=true` | Archive/restore |
| `POST` | `/Note/Delete` | `id` | Deletes the note |

---

## 13. AI Workspace Assistant — `AiBuilderController`

The assistant uses the Google Gemini API. Configure `Gemini:ApiKey` in User Secrets or the deployment secret store; `Gemini:Model` defaults to `gemini-3.5-flash-lite` with `gemini-2.5-pro` as the planner fallback.

| Method | Endpoint | Parameters | Response |
| :--- | :--- | :--- | :--- |
| `GET` | `/AiBuilder` or `/AiBuilder/Index` | `sessionId?` | Assistant page with the selected session |
| `GET` | `/AiBuilder/GetSessions` | — | **JSON** array of up to 50 sessions: `{ id, title, updatedAt }` |
| `GET` | `/AiBuilder/GetSessionMessages` | `sessionId` | **JSON** `{ id, title, messages: [{ role, content, executedActions, attachments, createdAt }] }`; 404 when not owned |
| `POST` | `/AiBuilder/DeleteSession` | `sessionId` | **JSON** `{ success: true }`; 404 when not owned |
| `POST` | `/AiBuilder/SendMessage` | multipart (below) | **JSON** chat result |

### `POST /AiBuilder/SendMessage`

| Field | Type | Rules |
| :--- | :--- | :--- |
| `sessionId` | `Guid?` | Omit to start a new session |
| `message` | `string?` | Required unless at least one attachment is supplied |
| `attachments` | `IFormFile[]` | Max **6** files, **15 MB** each |

Additional limits and formats:

- Total request size: **100 MB** (`RequestSizeLimit` / `MultipartBodyLengthLimit`).
- Allowed: PNG/JPEG/GIF/WebP/BMP images, PDF, CSV, TXT, MD, JSON, DOCX.
- DOCX and text formats are extracted server-side; images and PDFs use Gemini inline data when small, or the Gemini Files API when combined binary size exceeds **8 MB**.
- Only file **names** are persisted in `AiChatMessages.AttachmentsJson`; file bytes are not stored by TaskFlow.
- Missing `Gemini:ApiKey` → `503` with `{ "error": "..." }`.
- Chat rows are scoped to the signed-in user through `AiChatSessions.UserId`.

Example:

```http
POST /AiBuilder/SendMessage HTTP/1.1
Content-Type: multipart/form-data; boundary=----taskflow

------taskflow
Content-Disposition: form-data; name="message"

Create a sprint board for a mobile app team
------taskflow
Content-Disposition: form-data; name="attachments"; filename="brief.pdf"
Content-Type: application/pdf
...
```

Success response shape:

```json
{
  "sessionId": "…",
  "sessionTitle": "…",
  "reply": "…",
  "actions": ["Created project …"],
  "boardId": "…",
  "projectId": "…"
}
```

The exact fields depend on whether Gemini returned an `execute_workspace_action` function call; action failures return `400` with `{ error, sessionId, sessionTitle, reply }`.

---

## 14. Real-time notifications — SignalR

| Item | Value |
| :--- | :--- |
| Hub class | `TaskFlow.Web.Hubs.NotificationHub` (`[Authorize]`) |
| Endpoint | `/hubs/notifications` (`Program.cs`) |
| Client event | `ReceiveNotification` |
| Addressing | `Clients.User(userId)` — every open tab of the user receives the message |
| Server integration | `NotificationBroadcastInterceptor` broadcasts rows saved by `NotificationService` |

Client usage (`wwwroot/js/notifications.js`):

```js
const connection = new signalR.HubConnectionBuilder()
    .withUrl('/hubs/notifications')
    .build();

connection.on('ReceiveNotification', function (notification) {
    // update the bell badge / toast
});

await connection.start();
```

---

## 15. Static pages & status handling

| Method | Endpoint | Result |
| :--- | :--- | :--- |
| `GET` | `/` or `/Home/Index` | Landing page |
| `GET` | `/Home/Privacy` | Privacy page |
| `GET` | `/Home/AccessDenied` | 403 status page |
| `GET` | `/Home/Status?code={code}` | Friendly 404/403 page re-executed by `UseStatusCodePagesWithReExecute` |
| `GET` | `/Home/Error` | Exception page used by `UseExceptionHandler` | 

Health/readiness endpoints are not exposed; the application runs database migrations at startup before accepting requests.
