# TaskFlow — API & Endpoints Documentation

This document outlines the primary HTTP endpoints, AI assistant APIs, real-time SignalR hubs, and authentication routes implemented in **TaskFlow.Web**.

---

## 1. AI Workspace Assistant (`AiBuilderController`)

Handles natural language project generation and workspace automation using the **Google Gemini API**.

| Method | Endpoint | Description | Request Body / Params | Response |
| :--- | :--- | :--- | :--- | :--- |
| `POST` | `/AiBuilder/GenerateBoard` | Generates a full Kanban board with lists and task cards from a user prompt. | `{ "workspaceId": int, "prompt": string }` | `200 OK` (JSON board structure or redirect URL) |
| `POST` | `/AiBuilder/SuggestTasks` | Suggests actionable subtasks or checklist items for an existing card. | `{ "cardId": int, "context": string }` | `200 OK` (JSON array of suggested tasks) |

---

## 2. Workspaces & Boards (`WorkspaceController` & `BoardController`)

Manages multi-user workspaces, member invitations, and Kanban boards.

| Method | Endpoint | Description | Auth Required |
| :--- | :--- | :--- | :--- |
| `GET` | `/Workspace/Index` | Lists all workspaces owned by or shared with the authenticated user. | Yes |
| `POST` | `/Workspace/Create` | Creates a new workspace and assigns the creator as Owner. | Yes |
| `POST` | `/Workspace/InviteMember` | Invites a registered user to a workspace with a specific role. | Yes |
| `GET` | `/Board/Details/{id}` | Loads a Kanban board along with its columns, cards, labels, and members. | Yes |
| `POST` | `/Board/Create` | Creates a new Kanban board inside a workspace. | Yes |

---

## 3. Kanban Cards & Lists (`CardController` & `ListController`)

Supports drag-and-drop reordering, card details, checklists, and comments.

| Method | Endpoint | Description | Request Payload |
| :--- | :--- | :--- | :--- |
| `POST` | `/List/Create` | Adds a new column/list to a board. | `boardId`, `title` |
| `POST` | `/Card/Create` | Creates a new task card inside a column. | `listId`, `title`, `description` |
| `POST` | `/Card/Move` | Updates card position and target list after drag-and-drop. | `{ "cardId": int, "targetListId": int, "newOrder": int }` |
| `POST` | `/Card/AddComment` | Posts a comment on a card and triggers `@mention` notifications. | `cardId`, `content` |

---

## 4. Authentication & Account Recovery (`AccountController`)

Powered by **ASP.NET Core Identity** and **Gmail SMTP**.

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` / `POST` | `/Account/Register` | Registers a new user account and initializes security stamps. |
| `GET` / `POST` | `/Account/Login` | Authenticates user credentials and issues session cookies. |
| `GET` / `POST` | `/Account/ForgotPassword` | Generates a secure password reset token and emails the reset link via SMTP. |
| `GET` / `POST` | `/Account/ResetPassword` | Validates the reset token and updates the user's password. |

---

## 5. Real-Time Communication (`SignalR Hub`)

- **Hub Endpoint:** `/notificationHub`
- **Events:**
  - `ReceiveNotification`: Pushes real-time alerts to connected workspace members when tasks are assigned, moved, or commented on.