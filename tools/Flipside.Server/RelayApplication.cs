namespace Flipside.Server;

public static class RelayApplication
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
            builder.WebHost.UseUrls("http://127.0.0.1:5088");
        builder.Services.AddSingleton<RoomRelay>();
        builder.Services.AddHostedService(static services => services.GetRequiredService<RoomRelay>());

        var app = builder.Build();
        app.UseWebSockets();
        app.MapGet("/healthz", static () => Results.Text("Flipside relay ready"));
        app.Map("/race", static (HttpContext context, RoomRelay relay) => relay.AcceptAsync(context));
        return app;
    }
}
