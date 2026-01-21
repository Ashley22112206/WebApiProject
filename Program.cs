
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// --------------------------------------------------
// SERVICES
// --------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();


// --------------------------------------------------
// MIDDLEWARE 1: GLOBAL ERROR HANDLING
// (Must run FIRST)
// --------------------------------------------------
app.Use(async (context, next) =>
{
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ErrorHandlingMiddleware");

    try
    {
        await next();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Unhandled exception caught");

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";

        var errorJson = JsonSerializer.Serialize(new { error = "Internal server error." });
        await context.Response.WriteAsync(errorJson);
    }
});


// --------------------------------------------------
// MIDDLEWARE 2: AUTH MIDDLEWARE
// (Runs AFTER error handler but BEFORE logging)
// --------------------------------------------------
app.Use(async (context, next) =>
{
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("AuthMiddleware");

    string? path = context.Request.Path.Value?.ToLowerInvariant();

    // Allow unrestricted access to Swagger + root
    if (path == "/" || (path != null && path.StartsWith("/swagger")))
    {
        await next();
        return;
    }

    // Check Authorization header
    if (!context.Request.Headers.TryGetValue("Authorization", out var header))
    {
        context.Response.StatusCode = 401;
        await context.Response.WriteAsync("Missing Authorization header");
        return;
    }

    const string validToken = "valid-token";

    if (header != $"Bearer {validToken}")
    {
        context.Response.StatusCode = 401;
        await context.Response.WriteAsync("Invalid token");
        return;
    }

    await next();
});


// --------------------------------------------------
// MIDDLEWARE 3: LOGGING
// (Runs LAST in middleware chain, BEFORE MVC)
// --------------------------------------------------
app.Use(async (context, next) =>
{
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("LoggingMiddleware");

    string method = context.Request.Method;
    string path = context.Request.Path;

    logger.LogInformation("Incoming Request: {Method} {Path}", method, path);

    await next();

    int status = context.Response.StatusCode;
    logger.LogInformation("Response: {StatusCode} for {Method} {Path}", status, method, path);
});


// --------------------------------------------------
// SWAGGER (Development only)
// --------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


// --------------------------------------------------
// USER MANAGEMENT CRUD ENDPOINTS
// (In-memory list for demo)
// --------------------------------------------------
var users = new List<User>
{
    new User { Id = 1, Name = "Alice", Email = "alice@example.com" },
    new User { Id = 2, Name = "Bob", Email = "bob@example.com" }
};

// GET ALL USERS
app.MapGet("/api/users", () =>
{
    return Results.Ok(users);
});

// GET USER BY ID
app.MapGet("/api/users/{id:int}", (int id) =>
{
    var user = users.FirstOrDefault(u => u.Id == id);

    if (user is null)
        return Results.NotFound(new { message = "User not found." });

    return Results.Ok(user);
});

// CREATE USER
app.MapPost("/api/users", (User input) =>
{
    if (string.IsNullOrWhiteSpace(input.Name))
        return Results.BadRequest(new { message = "Name is required." });

    if (string.IsNullOrWhiteSpace(input.Email) || !input.Email.Contains("@"))
        return Results.BadRequest(new { message = "Valid email is required." });

    int nextId = users.Any() ? users.Max(x => x.Id) + 1 : 1;

    var newUser = new User
    {
        Id = nextId,
        Name = input.Name,
        Email = input.Email
    };

    users.Add(newUser);

    return Results.Created($"/api/users/{newUser.Id}", newUser);
});

// UPDATE USER
app.MapPut("/api/users/{id:int}", (int id, User update) =>
{
    var user = users.FirstOrDefault(u => u.Id == id);
    if (user is null)
        return Results.NotFound(new { message = "User not found." });

    if (string.IsNullOrWhiteSpace(update.Name))
        return Results.BadRequest(new { message = "Name is required." });

    if (string.IsNullOrWhiteSpace(update.Email) || !update.Email.Contains("@"))
        return Results.BadRequest(new { message = "Valid email is required." });

    user.Name = update.Name;
    user.Email = update.Email;

    return Results.NoContent();
});

// DELETE USER
app.MapDelete("/api/users/{id:int}", (int id) =>
{
    var user = users.FirstOrDefault(u => u.Id == id);
    if (user is null)
        return Results.NotFound(new { message = "User not found." });

    users.Remove(user);
    return Results.NoContent();
});


// Redirect root → Swagger
app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();


// --------------------------------------------------
// USER MODEL
// --------------------------------------------------
public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
}
