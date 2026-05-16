using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MangaReaderV3Web.Generated
{
    public interface IClientBase
    {
        HttpClient HttpClient { get; }
    }

    public class ClientBase : IClientBase
    {
        // Parameterless constructor for NSwag-generated clients
        public ClientBase()
        {
        }

        public ClientBase(HttpClient httpClient)
        {
            HttpClient = httpClient;
        }

        public HttpClient HttpClient { get; protected set; }
    }
}