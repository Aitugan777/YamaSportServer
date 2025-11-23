namespace YamaSportServer.Models
{
    public class BookingRequest
    {
        public int TrainingId { get; set; }
        public long ChatId { get; set; }
        public string Name { get; set; }
        public string PhoneNumber { get; set; }
    }
}
