using TodoApp.Api.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApiConfiguration(builder.Configuration)
    .AddApplicationServices();

var app = builder.Build();

app.UseApiConfiguration();

app.Run();

public partial class Program { }
