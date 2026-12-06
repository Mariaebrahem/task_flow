
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Services.Boards;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Security;
using TaskFlow.Services.Tasks;
using TaskFlow.Services.Teams;
using TaskFlow.Services.Workspaces;
using TaskFlow.Services.Tasks.Assignments;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Dashboard;
using TaskFlow.Services.Notifications;
using TaskFlow.Web.Hubs;
using TaskFlow.Web.Notifications;

namespace TaskFlow.Web
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            var dataProtectionBuilder = builder.Services
                .AddDataProtection()
                .SetApplicationName("TaskFlow");

            var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
            if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(keyRingPath))
            {
                throw new InvalidOperationException(
                    "DataProtection:KeyRingPath must be configured outside Development.");
            }

            if (!string.IsNullOrWhiteSpace(keyRingPath))
            {
                dataProtectionBuilder.PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
            }

            builder.Services.AddSingleton<IWebhookSecretProtector, DataProtectionWebhookSecretProtector>();
            builder.Services.AddScoped<IWorkspaceService, WorkspaceService>();
            //////////////////////////
            // Add services for Activity Log
            builder.Services.AddScoped<IActivityLogService, ActivityLogService>();
            //////////////////////////
            builder.Services.AddScoped<INotificationService, NotificationService>();
            /////////////////////////
            builder.Services.AddScoped<IDashboardService, DashboardService>();
            ///////////////////////////////////
            builder.Services.AddScoped<ITeamService, TeamService>();
            builder.Services.AddScoped<IProjectService, ProjectService>();
           
            builder.Services.AddScoped<IBoardService, BoardService>();
            builder.Services.AddScoped<ITaskService, TaskService>();
           builder.Services.AddScoped<ITaskAssignmentService,TaskAssignmentService>();

            // Real-time notifications: the hub is addressed by user id and
            // the interceptor pushes newly added Notification rows to that
            // user's open connections after a successful save.
            builder.Services.AddSignalR();
            builder.Services.AddScoped<NotificationBroadcastInterceptor>();

            // Database Configuration
            builder.Services.AddDbContext<ApplicationDbContext>((serviceProvider, options) =>
                options
                    .UseSqlServer(
                        builder.Configuration.GetConnectionString("DefaultConnection")
                    )
                    .AddInterceptors(
                        serviceProvider.GetRequiredService<NotificationBroadcastInterceptor>()));

            // ASP.NET Core Identity Configuration
            builder.Services
                .AddIdentity<ApplicationUser, IdentityRole>(options =>
                {
                    options.Password.RequiredLength = 8;
                    options.Password.RequireDigit = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireUppercase = true;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                    options.Lockout.MaxFailedAccessAttempts = 5;
                    options.Lockout.AllowedForNewUsers = true;
                })
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();

            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.LoginPath = "/Account/Login";
                options.AccessDeniedPath = "/Home/AccessDenied";
                options.SlidingExpiration = true;
            });
            // Add MVC services
            builder.Services.AddControllersWithViews();

            var app = builder.Build();

            // Configure HTTP request pipeline
            // Show the friendly error page instead of a blank 500 response,
            // in every environment. The exception is still logged.
            app.UseExceptionHandler("/Home/Error");

            if (!app.Environment.IsDevelopment())
            {
                app.UseHsts();
            }

            // Friendly pages for 404 and 403 responses that have no body.
            app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");

            app.UseHttpsRedirection();
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapStaticAssets();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.MapHub<NotificationHub>("/hubs/notifications");

            app.Run();
        }
    }
}
