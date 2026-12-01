using System.Net;

public class LegacyClient
{
    public void Send()
    {
        var request = WebRequest.Create("https://example.com");
    }
}
