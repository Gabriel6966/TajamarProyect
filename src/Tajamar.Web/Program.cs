using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tajamar")
    ?? throw new InvalidOperationException("Configura la conexión SQL Server en ConnectionStrings__Tajamar.");

builder.Services.AddDbContext<ReservasDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks();

var app = builder.Build();
app.MapHealthChecks("/health");
app.Run();
