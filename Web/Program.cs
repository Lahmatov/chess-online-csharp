// ============================================================================
// Точка входа веб-приложения. Отсюда начинается запуск сервера:
//     dotnet run --project Web
//
// Файл состоит из двух половин:
//   1) builder — регистрируем СЕРВИСЫ (объекты, которые приложение умеет выдавать);
//   2) app     — настраиваем, как обрабатываются входящие запросы.
// ============================================================================

using Chess.Web.Components;
using Chess.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Включаем Blazor с интерактивностью на стороне сервера.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Регистрируем хранилище комнат как Singleton — ОДИН объект на весь сервер.
// Именно поэтому два игрока из разных браузеров попадают в одну и ту же партию.
// Страницы получают его через "@inject GameRooms Rooms" (внедрение зависимостей).
builder.Services.AddSingleton<GameRooms>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
