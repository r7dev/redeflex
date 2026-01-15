namespace RedeFlex.ImagingAPI.Services
{
	public interface IOcrService
	{
		Task<string> ProcessImageAsync(Stream imageStream);
	}
}
