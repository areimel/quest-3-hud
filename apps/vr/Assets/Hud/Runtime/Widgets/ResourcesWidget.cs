using Hud.Core;

namespace Hud
{
    /// <summary>
    /// The headset's load, memory, temperature, storage and network speed, drawn by the chosen
    /// <see cref="IResourceSkin"/> from the feed of <see cref="ResourceService"/>.
    /// </summary>
    public sealed class ResourcesWidget : WidgetBase
    {
        public const string SkinKey = "skin", ShowKey = "show";

        ResourceService service;
        IResourceSkin skin;
        ResourceSnapshot shown;

        protected override void Build()
        {
            service = Ctx.Service<ResourceService>();
            skin = ResourceSkins.Create(Ctx.Placement.Option(SkinKey, ResourceSkins.DefaultName));
            skin.Build(new ResourceSkinContext
            {
                Ui = Ui, Root = Root, Section = Ctx.Section, Size = Ctx.Size,
                ContentSize = Ctx.ContentSize,
                Ids = OptionList.Parse(Ctx.Placement.Option(ShowKey, ""), ResourceCatalog.Ids)
            });
            shown = null;
            ShowLatest();
        }

        public override void Tick(HudTime now) { ShowLatest(); }

        void ShowLatest()
        {
            var latest = service.Latest;
            if (ReferenceEquals(latest, shown)) return;
            shown = latest;
            skin.Show(latest);
        }
    }
}
