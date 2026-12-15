using TodoApp.Api.Configuration;
using TodoApp.Api.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApiConfiguration(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddAuthConfiguration(builder.Configuration)
    .AddApplicationServices();

var app = builder.Build();

app.InitializeDatabase();
app.UseApiConfiguration();

app.Run();

public partial class Program { }
