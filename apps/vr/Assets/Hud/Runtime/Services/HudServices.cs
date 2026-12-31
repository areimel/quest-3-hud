using System;
using System.Collections.Generic;

namespace Hud
{
    /// <summary>Something that keeps running whether or not a widget is showing it (timers, weather).</summary>
    public interface IHudService
    {
        /// <summary>Called every frame with the current wall-clock time.</summary>
        void Tick(HudTime now);
    }

    /// <summary>The app-level services. Widgets reach them through their context.</summary>
    public sealed class HudServices : IDisposable
    {
        readonly Dictionary<Type, IHudService> byType = new Dictionary<Type, IHudService>();
        readonly List<IHudService> all = new List<IHudService>();

        /// <summary>The single list of services that exist.</summary>
        public static HudServices CreateAll(HudApp app)
        {
            var services = new HudServices();
            // First, so that what the others log while starting is kept.
            services.Add(new HudLogService(app));
            services.Add(new TextEntryService());
            services.Add(new TimerService(app));
            services.Add(new WeatherService(app));
            services.Add(new DescriberService(app));
            services.Add(new CatalogService(app));
            services.Add(new ResourceService());
            services.Add(new PhoneSensorService(app, PhoneSources.Create(app)));
            // Last, because it builds on the others, which app.Services cannot give it yet.
            services.Add(new LinkService(app, services, LinkParts.Create()));
            return services;
        }

        void Add<T>(T service) where T : class, IHudService
        {
            byType[typeof(T)] = service;
            all.Add(service);
        }

        public T Get<T>() where T : class, IHudService
        {
            IHudService s;
            return byType.TryGetValue(typeof(T), out s) ? (T)s : null;
        }

        public void Tick(HudTime now)
        {
            for (int i = 0; i < all.Count; i++) all[i].Tick(now);
        }

        /// <summary>
        /// Lets the services that hold requests or textures release them. Last made goes first, so
        /// the log, which is made first, still records what the others say as they close.
        /// </summary>
        public void Dispose()
        {
            for (int i = all.Count - 1; i >= 0; i--) (all[i] as IDisposable)?.Dispose();
        }
    }
}
