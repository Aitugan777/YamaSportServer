namespace YamaSportServer.Models
{
    public class SportType
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public long CreatedByAdminId { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; } = true; // Добавьте это
    }
}
