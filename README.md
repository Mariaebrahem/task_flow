# TaskFlow — AI-Powered Collaborative Project & Task Management

**TaskFlow** is a full-stack collaborative project and task management web application built with **ASP.NET Core** and **C#**. It combines Trello-style Kanban boards, real-time notifications, workspace collaboration, and an integrated **Gemini AI Workspace Assistant** to help teams organize, plan, and automate their workflows.

---

## Key Features

- **Workspaces & Role-Based Collaboration:** Create workspaces, invite members, and manage team permissions.
- **Interactive Kanban Boards:** Drag-and-drop task cards across customizable columns with quick actions, checklists, due dates, comments, and `@mentions`.
- **AI Workspace Assistant (Gemini):** Generate boards, task lists, and project structures automatically using natural language prompts.
- **Real-Time Notifications:** Instant updates across team members powered by **SignalR**.
- **Authentication & Account Recovery:** Full ASP.NET Core Identity authentication including Registration, Login, and **Forgot Password** recovery via Gmail SMTP.

---

## Tech Stack

- **Backend:** C#, ASP.NET Core MVC (`net10.0`), Entity Framework Core
- **Database:** SQL Server (`TaskFlowDB`)
- **Real-Time:** ASP.NET Core SignalR
- **AI Integration:** Google Gemini API
- **Frontend:** Razor Views, Bootstrap 5, Vanilla JavaScript, Custom CSS

---

## Solution Architecture

- `TaskFlow.Web` — MVC Controllers, Razor Views, SignalR Hubs, and static assets (`wwwroot`).
- `TaskFlow.Services` — Business logic, AI builder services, and email delivery services.
- `TaskFlow.Data` — EF Core `DbContext`, entity models, and database migrations.

---

## Getting Started (Local Setup)

### Prerequisites
- [.NET SDK](https://dotnet.microsoft.com/download) (.NET 10.0 or compatible)
- SQL Server / SQL Server Express
- A Google Gemini API Key (for AI features)
- A Gmail App Password (optional, for password reset emails)

### 1. Clone the Repository
```bash
git clone https://github.com/Mariaebrahem/task_flow.git
cd task_flow
```

### 2. Configure Secrets (`dotnet user-secrets`)
Sensitive credentials are never committed to source control. Run the following commands from the root directory to configure your local secrets:

```powershell
dotnet user-secrets init --project TaskFlow.Web

# Required for AI Workspace Assistant
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project TaskFlow.Web
dotnet user-secrets set "Gemini:Model" "gemini-3.5-flash-lite" --project TaskFlow.Web

# Optional: Required for sending Forgot Password emails via Gmail SMTP
dotnet user-secrets set "EmailSettings:SenderEmail" "your-email@gmail.com" --project TaskFlow.Web
dotnet user-secrets set "EmailSettings:Password" "YOUR_16_CHAR_GMAIL_APP_PASSWORD" --project TaskFlow.Web
```

### 3. Apply Database Migrations
Update the connection string in `TaskFlow.Web/appsettings.json` if needed, then apply EF Core migrations:

```powershell
dotnet ef database update --project TaskFlow.Data --startup-project TaskFlow.Web
```

### 4. Run the Application
```powershell
dotnet run --project TaskFlow.Web --launch-profile http
```
Open your browser and navigate to `http://localhost:5226`.