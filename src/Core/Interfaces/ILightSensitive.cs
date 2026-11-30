namespace SubZeroProtocol.Core.Interfaces
{
    /// <summary>
    /// Segregation interface (ISP) only for entities sensitive to flashlight beams, flares, or strobes.
    /// </summary>
    public interface ILightSensitive
    {
        void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe);
    }
}
