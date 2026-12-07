using Microsoft.Extensions.DependencyInjection;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    public static class TextRepairServiceCollectionExtensions
    {
        /// <summary>Registers ITextRepairService as a singleton (the lexicon is loaded once).</summary>
        public static IServiceCollection AddTextRepair(this IServiceCollection services,
                                                       Action<TextRepairOptions>? configure = null)
        {
            var builder = services.AddOptions<TextRepairOptions>();
            if (configure != null) builder.Configure(configure);

            services.AddSingleton<ITextRepairService, TextRepairService>();
            return services;
        }
    }
}
