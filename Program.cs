
using YamaSportServer.Services;

namespace YamaSportServer
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllers();
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            // ОБНОВЛЕННАЯ CORS ПОЛИТИКА
            builder.Services.AddCors(options =>
            {
                options.AddDefaultPolicy(policy =>
                {
                    policy.AllowAnyOrigin()   // Разрешить запросы с любых доменов
                          .AllowAnyHeader()   // Разрешить любые заголовки
                          .AllowAnyMethod();  // Разрешить любые методы (GET, POST, PUT и т.д.)
                });
            });

            // Регистрируем ваши сервисы
            builder.Services.AddSingleton<DataService>();
            builder.Services.AddSingleton<BotService>(provider =>
            {
                var dataService = provider.GetRequiredService<DataService>();
                var botToken = "8336738252:AAGUX_V39KdQSyioNGPx_ogE5YrEr4ixfRA";
                var mainAdminUsername = "aituk";
                return new BotService(botToken, mainAdminUsername, dataService);
            });

            // Регистрируем BotService как фоновую задачу
            //builder.Services.AddHostedService<BotBackgroundService>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            // ИСПОЛЬЗУЕМ CORS
            app.UseCors("AllowAll");

            app.UseHttpsRedirection(); // Раскомментируйте это
            app.UseAuthorization();
            app.MapControllers();

            Console.WriteLine("Сервер запущен...");
            Console.WriteLine("Бот запущен как фоновая служба...");

            app.Run();
        }
    }
}
