using Microsoft.Extensions.Configuration;
using System.IO;

namespace FUMiniHotel_ProjectPRN212.Helpers
{
    public static class ConfigurationHelper
    {
        private static IConfiguration? _configuration;

        static ConfigurationHelper()
        {
            var builder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
            
            _configuration = builder.Build();
        }

        public static string GetOpenAIApiKey()
        {
            return _configuration?["OpenAI:ApiKey"] ?? string.Empty;
        }

        public static string GetConnectionString()
        {
            return _configuration?.GetConnectionString("DefaultConnectionString") ?? string.Empty;
        }
    }
}


