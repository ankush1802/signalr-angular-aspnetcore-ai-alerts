using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Extensions.Tasks;
using ProductsApi.Approvals;
using ProductsApi.Auth;
using ProductsApi.Data;
using ProductsApi.Tools;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddIdentityCore<IdentityUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager();

var jwt = builder.Configuration.GetSection("Jwt");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt["Issuer"],
            ValidAudience = jwt["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // A browser cannot add a header to a WebSocket, so SignalR sends the token in the URL
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<ChangeRequestService>();
builder.Services.AddSingleton<ChangeRequestEvents>();
builder.Services.AddSignalR();

builder.Services.AddControllers();

// Let the Angular admin page (another origin) call this API from the browser
builder.Services.AddCors(options =>
    options.AddPolicy("AdminUi", policy => policy
        .WithOrigins("http://localhost:4300")
        .AllowAnyHeader()
        .AllowAnyMethod()));

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<ProductTools>()
    .WithTools<ChangeRequestTools>()
    // wait_for_review can run as an MCP task: the AI gets a task id at once, and the result later
    .WithTasks(new InMemoryMcpTaskStore { DefaultPollIntervalMs = 2000 }, options =>
        options.ExecutionModeSelector = call => call.Params?.Name == "wait_for_review"
            ? McpTaskExecutionMode.Optional
            : McpTaskExecutionMode.Synchronous);

var app = builder.Build();

// Demo only: create the database and seed data on startup
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
    await DemoSeed.RunAsync(scope.ServiceProvider, app.Configuration);
}

app.UseCors("AdminUi");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapMcp("/mcp").RequireAuthorization();
app.MapHub<ChangeRequestHub>("/hubs/change-requests", options =>
    options.CloseOnAuthenticationExpiration = true);

app.Run();
