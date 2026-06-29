using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PersonCrud.Api.Endpoints;
using PersonCrud.Api.Models;
using PersonCrud.Api.Services;
using PersonCrud.Api.Validators;

var MyAllowSpecificOrigins = "_myAllowSpecificOrigins";
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddCors(options =>
{
    options.AddPolicy(name: MyAllowSpecificOrigins,
                      policy =>
                      {
                          policy.WithOrigins("http://localhost:4200")
                          .AllowAnyHeader()
                          .AllowAnyMethod();
                      });
});

builder.Services.AddScoped<IValidator<Person>, PersonValidator>();
builder.Services.AddScoped<IValidator<CreatePersonDto>, CreatePersonDtoValidator>();
builder.Services.AddScoped<IValidator<UpdatePersonDto>, UpdatePersonDtoValidator>();

// Register RabbitMQ services
builder.Services.AddSingleton<IRabbitMqPublisher, RabbitMqPublisher>();
builder.Services.AddHostedService<PersonConsumerService>();

var app = builder.Build();

// Apply migrations on startup
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<AppDbContext>();
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogInformation("Applying database migrations...");
        
        int retries = 10;
        while (retries > 0)
        {
            try
            {
                context.Database.Migrate();
                logger.LogInformation("Database migrated successfully.");
                break;
            }
            catch (Exception ex)
            {
                retries--;
                if (retries == 0)
                {
                    logger.LogError(ex, "Failed to apply migrations after multiple retries.");
                    throw;
                }
                logger.LogWarning("Database migration failed. Retrying in 5 seconds... ({Message})", ex.Message);
                Thread.Sleep(5000);
            }
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred during database migration.");
    }
}

app.UseCors(MyAllowSpecificOrigins);

app.MapPersonEndpoints();

app.Run();
