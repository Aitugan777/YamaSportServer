using Microsoft.AspNetCore.Mvc;
using YamaSportServer.Models;
using YamaSportServer.Services;

namespace YamaSportServer.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TrainingController : ControllerBase
    {
        private readonly DataService _dataService;
        private readonly BotService _botService;
        private readonly ILogger<TrainingController> _logger;

        public TrainingController(DataService dataService, BotService botService, ILogger<TrainingController> logger)
        {
            _dataService = dataService;
            _botService = botService;
            _logger = logger;
        }

        [HttpGet("sports")]
        public IActionResult GetSports()
        {
            try
            {
                _logger.LogInformation("Запрос на получение видов спорта");

                var sports = _dataService.SportTypes
                    .Where(s => s.IsActive)
                    .Select(s => new
                    {
                        s.Id,
                        s.Name,
                        s.Description
                    })
                    .ToList();

                return Ok(sports);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при получении видов спорта");
                return StatusCode(500, new { error = "Internal server error" });
            }
        }

        [HttpGet("trainings/{sportId}")]
        public IActionResult GetTrainings(int sportId)
        {
            try
            {
                _logger.LogInformation($"Запрос на получение тренировок для вида спорта {sportId}");

                var trainings = _dataService.Trainings
                    .Where(t => t.SportTypeId == sportId && t.IsActive && t.StartTime > DateTime.Now)
                    .OrderBy(t => t.StartTime)
                    .Select(t => new
                    {
                        t.Id,
                        SportTypeId = t.SportTypeId,
                        SportTypeName = _dataService.SportTypes.FirstOrDefault(s => s.Id == t.SportTypeId)?.Name ?? "Тренировка",
                        StartTime = t.StartTime,
                        EndTime = t.EndTime,
                        t.MaxParticipants,
                        t.CurrentParticipants,
                        t.Commentary
                    })
                    .ToList();

                return Ok(trainings);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при получении тренировок для вида спорта {sportId}");
                return StatusCode(500, new { error = "Internal server error" });
            }
        }

        [HttpGet("training/{trainingId}")]
        public IActionResult GetTraining(int trainingId)
        {
            try
            {
                _logger.LogInformation($"Запрос на получение тренировки {trainingId}");

                var training = _dataService.Trainings.FirstOrDefault(t => t.Id == trainingId);
                if (training == null)
                {
                    return NotFound(new { error = "Тренировка не найдена" });
                }

                var sport = _dataService.SportTypes.FirstOrDefault(s => s.Id == training.SportTypeId);

                // Получаем список участников с их уровнями
                var participants = _dataService.Participants
                    .Where(p => p.TrainingId == trainingId && p.IsActive)
                    .Join(_dataService.Users,
                        p => p.ChatId,
                        u => u.ChatId,
                        (p, u) => new TrainingParticipantInfo
                        {
                            Name = u.FullName,
                            Level = u.Level
                        })
                    .ToList();

                var result = new
                {
                    training.Id,
                    SportName = sport?.Name ?? "Тренировка",
                    SportDescription = sport?.Description ?? "",
                    training.StartTime,
                    training.EndTime,
                    training.MaxParticipants,
                    training.CurrentParticipants,
                    training.Commentary,
                    Participants = participants
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при получении тренировки {trainingId}");
                return StatusCode(500, new { error = "Internal server error" });
            }
        }

        [HttpPost("booking")]
        public async Task<IActionResult> PostBooking([FromBody] BookingRequest bookingRequest)
        {
            try
            {
                _logger.LogInformation($"Запрос на бронирование тренировки {bookingRequest.TrainingId}");

                if (bookingRequest == null ||
                    string.IsNullOrEmpty(bookingRequest.Name) ||
                    string.IsNullOrEmpty(bookingRequest.PhoneNumber))
                {
                    return BadRequest(new { success = false, message = "Неверные данные" });
                }

                var training = _dataService.Trainings.FirstOrDefault(t => t.Id == bookingRequest.TrainingId);
                if (training == null)
                {
                    return NotFound(new { success = false, message = "Тренировка не найдена" });
                }

                // Проверяем, не записан ли уже пользователь
                var existingParticipant = _dataService.Participants
                    .FirstOrDefault(p => p.TrainingId == bookingRequest.TrainingId &&
                                       p.ChatId == bookingRequest.ChatId && p.IsActive);
                if (existingParticipant != null)
                {
                    return BadRequest(new { success = false, message = "Вы уже записаны на эту тренировку" });
                }

                // Проверяем наличие свободных мест
                if (training.CurrentParticipants >= training.MaxParticipants)
                {
                    return BadRequest(new { success = false, message = "Нет свободных мест" });
                }

                // Создаем или обновляем пользователя
                var user = _dataService.Users.FirstOrDefault(u => u.ChatId == bookingRequest.ChatId);
                if (user == null)
                {
                    user = new User
                    {
                        ChatId = bookingRequest.ChatId,
                        FullName = bookingRequest.Name,
                        PhoneNumber = bookingRequest.PhoneNumber,
                        Level = "Джуниор",
                        VisitCount = 0,
                        CreatedAt = DateTime.Now
                    };
                    _dataService.Users.Add(user);
                }
                else
                {
                    // Обновляем данные пользователя если они изменились
                    user.FullName = bookingRequest.Name;
                    user.PhoneNumber = bookingRequest.PhoneNumber;
                }

                var participant = new Participant
                {
                    Id = _dataService.Participants.Count > 0 ? _dataService.Participants.Max(p => p.Id) + 1 : 1,
                    TrainingId = bookingRequest.TrainingId,
                    ChatId = bookingRequest.ChatId,
                    Name = bookingRequest.Name,
                    PhoneNumber = bookingRequest.PhoneNumber,
                    RegisteredAt = DateTime.Now
                };

                _dataService.Participants.Add(participant);

                // Обновляем количество участников
                training.CurrentParticipants++;
                _dataService.SaveData();

                // Отправляем уведомление администратору
                await _botService.SendBookingNotificationAsync(participant, training);

                return Ok(new { success = true, message = "Запись успешно оформлена!" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при бронировании тренировки {bookingRequest?.TrainingId}");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("rating")]
        public IActionResult GetRating()
        {
            try
            {
                _logger.LogInformation("Запрос на получение рейтинга участников");

                var rating = _dataService.Users
                    .Where(u => !string.IsNullOrEmpty(u.FullName) && u.VisitCount > 0)
                    .OrderByDescending(u => u.VisitCount)
                    .ThenBy(u => u.FullName)
                    .Select(u => new
                    {
                        u.FullName,
                        u.Level,
                        u.VisitCount
                    })
                    .ToList();

                return Ok(rating);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при получении рейтинга участников");
                return StatusCode(500, new { error = "Internal server error" });
            }
        }

        [HttpPost("cancel-booking")]
        public IActionResult CancelBooking([FromBody] CancelBookingRequest request)
        {
            try
            {
                _logger.LogInformation($"Запрос на отмену бронирования тренировки {request.TrainingId}");

                var participant = _dataService.Participants
                    .FirstOrDefault(p => p.TrainingId == request.TrainingId &&
                                       p.ChatId == request.ChatId && p.IsActive);

                if (participant == null)
                {
                    return NotFound(new { success = false, message = "Запись не найдена" });
                }

                var training = _dataService.Trainings.FirstOrDefault(t => t.Id == request.TrainingId);
                if (training != null)
                {
                    training.CurrentParticipants = Math.Max(0, training.CurrentParticipants - 1);
                }

                participant.IsActive = false;
                _dataService.SaveData();

                return Ok(new { success = true, message = "Запись успешно отменена!" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при отмене бронирования тренировки {request?.TrainingId}");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("user/{chatId}")]
        public IActionResult GetUser(long chatId)
        {
            try
            {
                var user = _dataService.Users.FirstOrDefault(u => u.ChatId == chatId);
                if (user == null)
                {
                    return NotFound(new { error = "Пользователь не найден" });
                }

                // Получаем активные записи пользователя
                var bookings = _dataService.Participants
                    .Where(p => p.ChatId == chatId && p.IsActive &&
                               _dataService.Trainings.Any(t => t.Id == p.TrainingId && t.StartTime > DateTime.Now))
                    .Join(_dataService.Trainings,
                        p => p.TrainingId,
                        t => t.Id,
                        (p, t) => new
                        {
                            t.Id,
                            SportName = _dataService.SportTypes.FirstOrDefault(s => s.Id == t.SportTypeId)?.Name ?? "Тренировка",
                            t.StartTime,
                            t.EndTime
                        })
                    .ToList();

                var result = new
                {
                    user.ChatId,
                    user.FullName,
                    user.PhoneNumber,
                    user.Age,
                    user.VisitCount,
                    user.Level,
                    Bookings = bookings
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при получении пользователя {chatId}");
                return StatusCode(500, new { error = "Internal server error" });
            }
        }

        [HttpPost("user")]
        public IActionResult UpdateUser([FromBody] UserUpdateRequest request)
        {
            try
            {
                var user = _dataService.Users.FirstOrDefault(u => u.ChatId == request.ChatId);
                if (user == null)
                {
                    user = new User
                    {
                        ChatId = request.ChatId,
                        CreatedAt = DateTime.Now,
                        Level = "Джуниор",
                        VisitCount = 0
                    };
                    _dataService.Users.Add(user);
                }

                user.FullName = request.FullName;
                user.PhoneNumber = request.PhoneNumber;
                user.Age = request.Age;

                _dataService.SaveData();

                return Ok(new { success = true, message = "Данные успешно обновлены!" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Ошибка при обновлении пользователя {request?.ChatId}");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("rules")]
        public IActionResult GetRules()
        {
            var rules = new
            {
                Title = "Правила зала",
                Content = @"1. Приходите на тренировку за 10-15 минут до начала
2. Иметь при себе сменную обувь и спортивную форму
3. Соблюдайте технику безопасности
4. Уважайте других участников и тренера
5. Не опаздывайте на тренировки
6. Предупредите тренера при отмене записи
7. Соблюдайте чистоту в раздевалках и зале"
            };

            return Ok(rules);
        }

        [HttpPost("update-levels")]
        public IActionResult UpdateLevels()
        {
            try
            {
                _logger.LogInformation("Обновление уровней пользователей");

                foreach (var user in _dataService.Users)
                {
                    // Подсчитываем завершенные тренировки (прошедшие тренировки с активной записью)
                    var completedTrainings = _dataService.Participants
                        .Where(p => p.ChatId == user.ChatId && p.IsActive)
                        .Join(_dataService.Trainings,
                            p => p.TrainingId,
                            t => t.Id,
                            (p, t) => new { p, t })
                        .Where(x => x.t.StartTime < DateTime.Now)
                        .Count();

                    user.VisitCount = completedTrainings;

                    // Обновляем уровень на основе количества посещений
                    if (completedTrainings >= 15)
                    {
                        user.Level = "Сеньйор";
                    }
                    else if (completedTrainings >= 5)
                    {
                        user.Level = "Мидл";
                    }
                    else
                    {
                        user.Level = "Джуниор";
                    }
                }

                _dataService.SaveData();

                return Ok(new { success = true, message = "Уровни успешно обновлены!" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при обновлении уровней");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("test")]
        public IActionResult Test()
        {
            return Ok(new { message = "Server is working!", timestamp = DateTime.Now });
        }
    }

    // Новые классы для запросов
    public class CancelBookingRequest
    {
        public int TrainingId { get; set; }
        public long ChatId { get; set; }
    }

    public class UserUpdateRequest
    {
        public long ChatId { get; set; }
        public string FullName { get; set; }
        public string PhoneNumber { get; set; }
        public int Age { get; set; }
    }
}
