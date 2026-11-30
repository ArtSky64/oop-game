using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Interfaces
{
    public interface IInteractable
    {
        Vec2 Position { get; }
        float InteractionRadius { get; }
        string PromptText { get; }
        bool CanInteract(object actor);
        void Interact(object actor);
    }
}
