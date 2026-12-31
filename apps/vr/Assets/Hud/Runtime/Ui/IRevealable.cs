namespace Hud
{
    /// <summary>A graphic an entrance can fill in, from 0 (nothing lit) to 1, where it rests.</summary>
    public interface IRevealable
    {
        float Reveal { set; }
    }
}
