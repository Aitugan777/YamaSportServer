using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using YamaSportServer.Models;

namespace YamaSportServer.Services
{
    public class DataService
    {
        private const string DataFolder = "Data";
        private const string UsersFile = "users.json";
        private const string SportsFile = "sports.json";
        private const string TrainingsFile = "trainings.json";
        private const string ParticipantsFile = "participants.json";

        public List<User> Users { get; private set; }
        public List<SportType> SportTypes { get; private set; }
        public List<Training> Trainings { get; private set; }
        public List<Participant> Participants { get; private set; }

        public DataService()
        {
            EnsureDataDirectoryExists();
            LoadData();
        }

        private void EnsureDataDirectoryExists()
        {
            try
            {
                if (!Directory.Exists(DataFolder))
                {
                    Directory.CreateDirectory(DataFolder);
                    Console.WriteLine($"Created directory: {DataFolder}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating directory {DataFolder}: {ex.Message}");
            }
        }

        private string GetFilePath(string filename)
        {
            return Path.Combine(DataFolder, filename);
        }

        private void LoadData()
        {
            Users = LoadFromFile<List<User>>(UsersFile) ?? new List<User>();
            SportTypes = LoadFromFile<List<SportType>>(SportsFile) ?? new List<SportType>();
            Trainings = LoadFromFile<List<Training>>(TrainingsFile) ?? new List<Training>();
            Participants = LoadFromFile<List<Participant>>(ParticipantsFile) ?? new List<Participant>();
        }

        public void SaveData()
        {
            SaveToFile(UsersFile, Users);
            SaveToFile(SportsFile, SportTypes);
            SaveToFile(TrainingsFile, Trainings);
            SaveToFile(ParticipantsFile, Participants);
        }

        private T LoadFromFile<T>(string filename) where T : class
        {
            try
            {
                string filePath = GetFilePath(filename);
                if (File.Exists(filePath))
                {
                    var json = File.ReadAllText(filePath);
                    return JsonSerializer.Deserialize<T>(json);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading {filename}: {ex.Message}");
            }
            return null;
        }

        private void SaveToFile<T>(string filename, T data)
        {
            try
            {
                string filePath = GetFilePath(filename);
                var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(filePath, json);
                Console.WriteLine($"Successfully saved {filename}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving {filename}: {ex.Message}");
            }
        }
    }
}
