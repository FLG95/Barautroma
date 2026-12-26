public interface IUsable
{
    bool Use(PlayerMovement player);
    void OnUseHold(PlayerMovement player) { }
    void OnUseRelease(PlayerMovement player) { }
}