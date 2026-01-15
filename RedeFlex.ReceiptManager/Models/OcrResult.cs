namespace RedeFlex.ReceiptManager.Models
{
	public class OcrResult
	{
		public bool Success { get; set; }
		public string? LinhaDigitavel { get; set; }
		public string? Message { get; set; }
		public string? RawText { get; set; }
		public List<string> PossiveisLinhas { get; set; } = new();
	}
}
