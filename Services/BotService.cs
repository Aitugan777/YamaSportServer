using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using YamaSportServer.Models;

namespace YamaSportServer.Services
{
    public class BotService
    {
        private readonly TelegramBotClient _botClient;
        private readonly DataService _dataService;
        private readonly string _mainAdminUsername;
        private Dictionary<long, string> _userStates = new Dictionary<long, string>();
        private Dictionary<long, object> _userTempData = new Dictionary<long, object>();

        public BotService(string token, string mainAdminUsername, DataService dataService)
        {
            _botClient = new TelegramBotClient(token);
            _mainAdminUsername = mainAdminUsername;
            _dataService = dataService;
        }

        public async Task StartBotAsync()
        {
            var me = await _botClient.GetMe();

            _botClient.StartReceiving(UpdateHandler, ErrorHandler);

            // Запускаем фонтовую задачу для уведомлений
            _ = Task.Run(async () => await CheckTrainingNotificationsAsync());
        }

        private async Task UpdateHandler(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
        {
            try
            {
                if (update.Type == UpdateType.Message && update.Message != null)
                {
                    await HandleMessageAsync(update.Message);
                }
                else if (update.Type == UpdateType.CallbackQuery && update.CallbackQuery != null)
                {
                    await HandleCallbackQueryAsync(update.CallbackQuery);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error handling update: {ex.Message}");
            }
        }

        private Task ErrorHandler(ITelegramBotClient botClient, Exception error, CancellationToken cancellationToken)
        {
            Console.WriteLine($"Error: {error.Message}");
            return Task.CompletedTask;
        }

        private async Task HandleMessageAsync(Message message)
        {
            var chatId = message.Chat.Id;
            var user = GetOrCreateUser(chatId, message.From.Username);

            if (_userStates.ContainsKey(chatId) && !string.IsNullOrEmpty(message.Text))
            {
                await HandleUserState(chatId, message.Text, user);
                return;
            }

            if (user.IsAdmin)
            {
                await ShowAdminMenu(chatId);
            }
            else
            {
                await ShowUserMenu(chatId);
            }
        }

        public async Task SendBookingNotificationAsync(Participant participant, Training training)
        {
            try
            {
                var sportName = _dataService.SportTypes.FirstOrDefault(s => s.Id == training.SportTypeId)?.Name ?? "Неизвестно";

                var message = $"🎯 Новая запись на тренировку!\n\n" +
                             $"👤 Клиент: {participant.Name}\n" +
                             $"📞 Телефон: {participant.PhoneNumber}\n" +
                             $"🏆 Вид спорта: {sportName}\n" +
                             $"⏰ Время: {training.StartTime:dd.MM.yyyy HH:mm}\n" +
                             $"📅 Зарегистрирован: {participant.RegisteredAt:dd.MM.yyyy HH:mm}";

                // Отправляем сообщение всем администраторам
                var admins = _dataService.Users.Where(u => u.IsAdmin).ToList();
                foreach (var admin in admins)
                {
                    try
                    {
                        await _botClient.SendMessage(admin.ChatId, message);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Не удалось отправить уведомление администратору {admin.ChatId}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка отправки уведомления: {ex.Message}");
            }
        }

        private async Task HandleCallbackQueryAsync(CallbackQuery callbackQuery)
        {
            var chatId = callbackQuery.Message.Chat.Id;
            var data = callbackQuery.Data;
            var user = GetOrCreateUser(chatId, callbackQuery.From.Username);

            if (data.StartsWith("sport_"))
            {
                var sportId = int.Parse(data.Split('_')[1]);
                await ShowTrainingsForSport(chatId, sportId);
            }
            else if (data.StartsWith("training_"))
            {
                var trainingId = int.Parse(data.Split('_')[1]);
                await ShowTrainingDetails(chatId, trainingId);
            }
            else if (data.StartsWith("register_"))
            {
                var trainingId = int.Parse(data.Split('_')[1]);
                await StartRegistration(chatId, trainingId);
            }
            else if (data == "view_sports")
            {
                await ShowSports(chatId);
            }
            else if (data == "view_trainings")
            {
                await ShowAllTrainings(chatId);
            }
            else if (data == "admin_view_trainings")
            {
                await AdminShowTrainings(chatId);
            }
            else if (data == "admin_create_sport")
            {
                await StartCreateSport(chatId);
            }
            else if (data == "admin_create_training")
            {
                await StartCreateTraining(chatId);
            }
            else if (data == "admin_manage_admins")
            {
                await ShowAdminManagement(chatId);
            }

            await _botClient.AnswerCallbackQuery(callbackQuery.Id);
        }

        private async Task HandleUserState(long chatId, string messageText, Models.User user)
        {
            var state = _userStates[chatId];

            switch (state)
            {
                case "waiting_sport_name":
                    _userTempData[chatId] = new { Name = messageText };
                    _userStates[chatId] = "waiting_sport_description";
                    await _botClient.SendMessage(chatId, "Введите описание вида спорта:");
                    break;

                case "waiting_sport_description":
                    var sportData = _userTempData[chatId] as dynamic;
                    CreateSportType(sportData.Name, messageText, chatId);
                    _userStates.Remove(chatId);
                    _userTempData.Remove(chatId);
                    await _botClient.SendMessage(chatId, "Вид спорта успешно создан!");
                    await ShowAdminMenu(chatId);
                    break;

                case "waiting_training_sport":
                    if (int.TryParse(messageText, out int sportId))
                    {
                        _userTempData[chatId] = new { SportId = sportId };
                        _userStates[chatId] = "waiting_training_start";
                        await _botClient.SendMessage(chatId, "Введите дату и время начала тренировки (формат: dd.MM.yyyy HH:mm):");
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, "Неверный формат ID. Попробуйте снова:");
                    }
                    break;

                case "waiting_training_start":
                    if (DateTime.TryParseExact(messageText, "dd.MM.yyyy HH:mm", null, System.Globalization.DateTimeStyles.None, out DateTime startTime))
                    {
                        var trainingData = _userTempData[chatId] as dynamic;
                        _userTempData[chatId] = new { SportId = trainingData.SportId, StartTime = startTime };
                        _userStates[chatId] = "waiting_training_end";
                        await _botClient.SendMessage(chatId, "Введите дату и время окончания тренировки (формат: dd.MM.yyyy HH:mm):");
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, "Неверный формат даты. Используйте формат dd.MM.yyyy HH:mm:");
                    }
                    break;

                case "waiting_training_end":
                    if (DateTime.TryParseExact(messageText, "dd.MM.yyyy HH:mm", null, System.Globalization.DateTimeStyles.None, out DateTime endTime))
                    {
                        var trainingData = _userTempData[chatId] as dynamic;
                        _userTempData[chatId] = new
                        {
                            SportId = trainingData.SportId,
                            StartTime = trainingData.StartTime,
                            EndTime = endTime
                        };
                        _userStates[chatId] = "waiting_training_max";
                        await _botClient.SendMessage(chatId, "Введите максимальное количество участников:");
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, "Неверный формат даты. Используйте формат dd.MM.yyyy HH:mm:");
                    }
                    break;

                case "waiting_training_max":
                    if (int.TryParse(messageText, out int maxParticipants))
                    {
                        var trainingData = _userTempData[chatId] as dynamic;
                        CreateTraining(trainingData.SportId, trainingData.StartTime, trainingData.EndTime, maxParticipants, chatId);
                        _userStates.Remove(chatId);
                        _userTempData.Remove(chatId);
                        await _botClient.SendMessage(chatId, "Тренировка успешно создана!");
                        await ShowAdminMenu(chatId);
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, "Неверный формат числа. Попробуйте снова:");
                    }
                    break;

                case "waiting_registration_name":
                    _userTempData[chatId] = new { Name = messageText, TrainingId = _userTempData[chatId] };
                    _userStates[chatId] = "waiting_registration_phone";
                    await _botClient.SendMessage(chatId, "Введите ваш номер телефона:");
                    break;

                case "waiting_registration_phone":
                    var regData = _userTempData[chatId] as dynamic;
                    _userTempData[chatId] = new
                    {
                        Name = regData.Name,
                        Phone = messageText,
                        TrainingId = regData.TrainingId
                    };
                    _userStates[chatId] = "waiting_registration_count";
                    await _botClient.SendMessage(chatId, "Введите количество человек:");
                    break;

                case "waiting_registration_count":
                    if (int.TryParse(messageText, out int peopleCount))
                    {
                        var finalData = _userTempData[chatId] as dynamic;
                        var success = RegisterForTraining((int)finalData.TrainingId, chatId, finalData.Name, finalData.Phone, peopleCount);

                        _userStates.Remove(chatId);
                        _userTempData.Remove(chatId);

                        if (success)
                        {
                            await _botClient.SendMessage(chatId, "Вы успешно записались на тренировку!");
                        }
                        else
                        {
                            await _botClient.SendMessage(chatId, "Не удалось записаться на тренировку. Возможно, недостаточно мест.");
                        }
                        await ShowUserMenu(chatId);
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, "Неверный формат числа. Попробуйте снова:");
                    }
                    break;

                case "waiting_admin_username":
                    var targetUsername = messageText.TrimStart('@');
                    AddAdmin(targetUsername);
                    _userStates.Remove(chatId);
                    await _botClient.SendMessage(chatId, $"Пользователь @{targetUsername} добавлен как администратор");
                    await ShowAdminMenu(chatId);
                    break;
            }
        }

        // Вспомогательные методы для работы с данными
        private Models.User GetOrCreateUser(long chatId, string username)
        {
            var user = _dataService.Users.FirstOrDefault(u => u.ChatId == chatId);
            if (user == null)
            {
                user = new Models.User
                {
                    ChatId = chatId,
                    Username = username,
                    IsAdmin = username == _mainAdminUsername,
                    CreatedAt = DateTime.Now
                };
                _dataService.Users.Add(user);
                _dataService.SaveData();
            }
            return user;
        }

        private void CreateSportType(string name, string description, long createdBy)
        {
            var sport = new SportType
            {
                Id = _dataService.SportTypes.Count + 1,
                Name = name,
                Description = description,
                CreatedByAdminId = createdBy,
                CreatedAt = DateTime.Now
            };
            _dataService.SportTypes.Add(sport);
            _dataService.SaveData();
        }

        private void CreateTraining(int sportTypeId, DateTime startTime, DateTime endTime, int maxParticipants, long createdBy)
        {
            var training = new Training
            {
                Id = _dataService.Trainings.Count + 1,
                SportTypeId = sportTypeId,
                StartTime = startTime,
                EndTime = endTime,
                MaxParticipants = maxParticipants,
                CurrentParticipants = 0,
                CreatedByAdminId = createdBy,
                CreatedAt = DateTime.Now,
                IsActive = true
            };
            _dataService.Trainings.Add(training);
            _dataService.SaveData();
        }

        private bool RegisterForTraining(int trainingId, long chatId, string name, string phone, int numberOfPeople)
        {
            var training = _dataService.Trainings.FirstOrDefault(t => t.Id == trainingId && t.IsActive);
            if (training == null || training.CurrentParticipants + numberOfPeople > training.MaxParticipants)
                return false;

            var participant = new Participant
            {
                Id = _dataService.Participants.Count + 1,
                TrainingId = trainingId,
                ChatId = chatId,
                Name = name,
                PhoneNumber = phone,
                RegisteredAt = DateTime.Now
            };

            training.CurrentParticipants += numberOfPeople;
            _dataService.Participants.Add(participant);
            _dataService.SaveData();
            return true;
        }

        private void AddAdmin(string username)
        {
            var user = _dataService.Users.FirstOrDefault(u => u.Username == username);
            if (user != null)
            {
                user.IsAdmin = true;
                _dataService.SaveData();
            }
        }

        // Методы для отображения меню и информации
        private async Task ShowAdminMenu(long chatId)
        {
            var keyboard = new InlineKeyboardMarkup(new[]
            {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 Активные тренировки", "admin_view_trainings"),
                InlineKeyboardButton.WithCallbackData("➕ Создать вид спорта", "admin_create_sport")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🎯 Создать тренировку", "admin_create_training"),
                InlineKeyboardButton.WithCallbackData("👥 Управление админами", "admin_manage_admins")
            }
        });

            await _botClient.SendMessage(chatId, "Админ панель:", replyMarkup: keyboard);
        }

        private async Task ShowUserMenu(long chatId)
        {
            var keyboard = new InlineKeyboardMarkup(new[]
            {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏃 Виды спорта", "view_sports"),
                InlineKeyboardButton.WithCallbackData("📅 Все тренировки", "view_trainings")
            }
        });

            await _botClient.SendMessage(chatId, "Главное меню:", replyMarkup: keyboard);
        }

        private async Task ShowSports(long chatId)
        {
            var sports = _dataService.SportTypes;
            if (!sports.Any())
            {
                await _botClient.SendMessage(chatId, "Пока нет доступных видов спорта.");
                return;
            }

            var keyboardButtons = sports.Select(sport =>
                new[] { InlineKeyboardButton.WithCallbackData(sport.Name, $"sport_{sport.Id}") }
            ).ToList();

            var keyboard = new InlineKeyboardMarkup(keyboardButtons);
            await _botClient.SendMessage(chatId, "Выберите вид спорта:", replyMarkup: keyboard);
        }

        private async Task ShowTrainingsForSport(long chatId, int sportId)
        {
            var trainings = _dataService.Trainings
                .Where(t => t.SportTypeId == sportId && t.IsActive && t.StartTime > DateTime.Now)
                .OrderBy(t => t.StartTime)
                .ToList();

            var sport = _dataService.SportTypes.First(s => s.Id == sportId);

            if (!trainings.Any())
            {
                await _botClient.SendMessage(chatId, $"На данный момент нет активных тренировок по {sport.Name}.");
                return;
            }

            var message = $"🏃 Тренировки по {sport.Name}:\n\n";

            foreach (var training in trainings)
            {
                message += $"{training.Id}. {training.StartTime:dd.MM.yyyy HH:mm} - {training.EndTime:HH:mm}\n";
                message += $"👥 {training.CurrentParticipants}/{training.MaxParticipants} участников\n\n";
            }

            var keyboardButtons = trainings.Select(training =>
                new[] { InlineKeyboardButton.WithCallbackData($"Выбрать {training.Id}", $"training_{training.Id}") }
            ).ToList();

            var keyboard = new InlineKeyboardMarkup(keyboardButtons);
            await _botClient.SendMessage(chatId, message, replyMarkup: keyboard);
        }

        private async Task ShowTrainingDetails(long chatId, int trainingId)
        {
            var training = _dataService.Trainings.First(t => t.Id == trainingId);
            var sport = _dataService.SportTypes.First(s => s.Id == training.SportTypeId);

            var message = $"🏃 {sport.Name}\n";
            message += $"📅 {training.StartTime:dd.MM.yyyy HH:mm} - {training.EndTime:HH:mm}\n";
            message += $"👥 Участников: {training.CurrentParticipants}/{training.MaxParticipants}\n";
            message += $"📝 {sport.Description}\n\n";

            var availableSpots = training.MaxParticipants - training.CurrentParticipants;

            if (availableSpots > 0)
            {
                var keyboard = new InlineKeyboardMarkup(new[]
                {
                new[] { InlineKeyboardButton.WithCallbackData("✅ Записаться", $"register_{training.Id}") }
            });
                await _botClient.SendMessage(chatId, message, replyMarkup: keyboard);
            }
            else
            {
                message += "❌ Мест нет";
                await _botClient.SendMessage(chatId, message);
            }
        }

        private async Task StartRegistration(long chatId, int trainingId)
        {
            _userStates[chatId] = "waiting_registration_name";
            _userTempData[chatId] = trainingId;
            await _botClient.SendMessage(chatId, "Введите ваше имя:");
        }

        private async Task AdminShowTrainings(long chatId)
        {
            var trainings = _dataService.Trainings
                .Where(t => t.IsActive && t.StartTime > DateTime.Now)
                .OrderBy(t => t.StartTime)
                .ToList();

            if (!trainings.Any())
            {
                await _botClient.SendMessage(chatId, "Нет активных тренировок.");
                return;
            }

            var message = "📋 Активные тренировки:\n\n";

            foreach (var training in trainings)
            {
                var sport = _dataService.SportTypes.First(s => s.Id == training.SportTypeId);
                var participants = _dataService.Participants.Where(p => p.TrainingId == training.Id).ToList();

                message += $"🏃 {sport.Name}\n";
                message += $"📅 {training.StartTime:dd.MM.yyyy HH:mm} - {training.EndTime:HH:mm}\n";
                message += $"👥 {training.CurrentParticipants}/{training.MaxParticipants}\n";

                if (participants.Any())
                {
                    message += "Записались:\n";
                    foreach (var participant in participants)
                    {
                        message += $"- {participant.Name} ({participant.PhoneNumber})\n";
                    }
                }
                message += "\n";
            }

            await _botClient.SendMessage(chatId, message);
        }

        private async Task StartCreateSport(long chatId)
        {
            _userStates[chatId] = "waiting_sport_name";
            await _botClient.SendMessage(chatId, "Введите название вида спорта:");
        }

        private async Task StartCreateTraining(long chatId)
        {
            var sports = _dataService.SportTypes;
            if (!sports.Any())
            {
                await _botClient.SendMessage(chatId, "Сначала создайте хотя бы один вид спорта.");
                return;
            }

            var message = "Доступные виды спорта:\n";
            foreach (var sport in sports)
            {
                message += $"{sport.Id}. {sport.Name}\n";
            }
            message += "\nВведите ID вида спорта для тренировки:";

            _userStates[chatId] = "waiting_training_sport";
            await _botClient.SendMessage(chatId, message);
        }

        private async Task ShowAdminManagement(long chatId)
        {
            var admins = _dataService.Users.Where(u => u.IsAdmin).ToList();
            var message = "Текущие администраторы:\n";

            foreach (var admin in admins)
            {
                message += $"- @{admin.Username}\n";
            }

            message += "\nВведите username пользователя для добавления в администраторы (без @):";

            _userStates[chatId] = "waiting_admin_username";
            await _botClient.SendMessage(chatId, message);
        }

        private async Task ShowAllTrainings(long chatId)
        {
            var trainings = _dataService.Trainings
                .Where(t => t.IsActive && t.StartTime > DateTime.Now)
                .OrderBy(t => t.StartTime)
                .ToList();

            if (!trainings.Any())
            {
                await _botClient.SendMessage(chatId, "На данный момент нет активных тренировок.");
                return;
            }

            var message = "📅 Все тренировки:\n\n";

            foreach (var training in trainings)
            {
                var sport = _dataService.SportTypes.First(s => s.Id == training.SportTypeId);
                message += $"🏃 {sport.Name}\n";
                message += $"📅 {training.StartTime:dd.MM.yyyy HH:mm} - {training.EndTime:HH:mm}\n";
                message += $"👥 {training.CurrentParticipants}/{training.MaxParticipants}\n\n";
            }

            await _botClient.SendMessage(chatId, message);
        }

        // Фоновая задача для уведомлений
        private async Task CheckTrainingNotificationsAsync()
        {
            while (true)
            {
                try
                {
                    var now = DateTime.Now;
                    var trainingsToNotify = _dataService.Trainings
                        .Where(t => t.IsActive &&
                                   t.StartTime > now &&
                                   t.StartTime <= now.AddMinutes(30) &&
                                   !_dataService.Participants.Any(p => p.TrainingId == t.Id && p.Name == "NOTIFIED"))
                        .ToList();

                    foreach (var training in trainingsToNotify)
                    {
                        var admin = _dataService.Users.FirstOrDefault(u => u.ChatId == training.CreatedByAdminId);
                        if (admin != null)
                        {
                            var sport = _dataService.SportTypes.First(s => s.Id == training.SportTypeId);
                            var participants = _dataService.Participants.Where(p => p.TrainingId == training.Id).ToList();

                            var message = $"🔔 Напоминание: тренировка по {sport.Name} начнется через 30 минут!\n";
                            message += $"📅 {training.StartTime:dd.MM.yyyy HH:mm}\n";
                            message += $"👥 Записалось: {training.CurrentParticipants} человек\n";

                            if (participants.Any())
                            {
                                message += "Список участников:\n";
                                foreach (var participant in participants)
                                {
                                    message += $"- {participant.Name} ({participant.PhoneNumber})\n";
                                }
                            }

                            await _botClient.SendMessage(admin.ChatId, message);

                            // Добавляем маркер, что уведомление отправлено
                            var notificationMarker = new Participant
                            {
                                Id = _dataService.Participants.Count + 1,
                                TrainingId = training.Id,
                                ChatId = 0,
                                Name = "NOTIFIED",
                                PhoneNumber = "",
                                RegisteredAt = DateTime.Now
                            };
                            _dataService.Participants.Add(notificationMarker);
                        }
                    }

                    _dataService.SaveData();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error in notification service: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromMinutes(1)); // Проверяем каждую минуту
            }
        }
    }
}
