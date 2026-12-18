namespace BOCCHI.Automator.Services;

public enum PotsTreasurePhase
{
    Off,
    Hunting,
    HuntingCarrots,
    DoingPots
}

public interface IPotsTreasureMode : Ocelot.Lifecycle.IOnUpdate
{
    bool Running { get; }

    bool Paused { get; }

    PotsTreasurePhase Phase { get; }

    bool HuntsCarrots { get; }

    void Toggle(bool carrots = false);

    void Pause();

    void Resume();

    void ResumeTreasureHunt();

    bool ManagedByMobFarmer { get; }

    bool StartManagedFromFarmer();

    bool StartManagedHuntFromFarmer();

    void StopManagedFromFarmer();
}
