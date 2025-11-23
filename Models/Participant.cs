namespace YamaSportServer.Models
{
    public class Participant
    {
        public int Id { get; set; }
        public int TrainingId { get; set; }
        public long ChatId { get; set; }
        public string Name { get; set; }
        public string PhoneNumber { get; set; }
        public DateTime RegisteredAt { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
