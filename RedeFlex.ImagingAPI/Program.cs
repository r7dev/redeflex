using Microsoft.AspNetCore.Http.Features;
using RedeFlex.ImagingAPI.Services;

var builder = WebApplication.CreateBuilder(args);

// Configurar tamanho máximo de upload
builder.Services.Configure<FormOptions>(options =>
{
	options.MultipartBodyLengthLimit = 52428800; // 50MB
});

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Registrar serviços
builder.Services.AddScoped<IOcrService, TesseractOcrService>();
builder.Services.AddScoped<IPdfService, PdfService>();

// Configurar CORS para Blazor
builder.Services.AddCors(options =>
{
	options.AddPolicy("AllowBlazor", policy =>
	{
		policy.WithOrigins("https://localhost:7002", "http://localhost:5002")
			  .AllowAnyHeader()
			  .AllowAnyMethod();
	});
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
