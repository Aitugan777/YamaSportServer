namespace YamaSportServer.Models
{
    public class User
    {
        public long ChatId { get; set; }
        public string Username { get; set; }
        public string FullName { get; set; }
        public string PhoneNumber { get; set; }
        public int Age { get; set; }
        public int VisitCount { get; set; }
        public string Level { get; set; } = "Джуниор";
        public bool IsAdmin { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
