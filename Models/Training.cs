namespace YamaSportServer.Models
{
    public class Training
    {
        public int Id { get; set; }
        public int SportTypeId { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int MaxParticipants { get; set; }
        public int CurrentParticipants { get; set; }
        public string Commentary { get; set; }
        public long CreatedByAdminId { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
