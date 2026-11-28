/// <summary>
/// What the title screen asked for, handed to the observatory scene once: play the route of
/// missions, or explore the sky freely. Opening the observatory scene directly (in the Editor)
/// leaves it unset, and the missions start as before.
/// </summary>
public static class ObservatorySession
{
    private static bool hasRequest;
    private static bool requestedMissionMode = true;

    public static void RequestMissionMode(bool missionMode)
    {
        hasRequest = true;
        requestedMissionMode = missionMode;
    }

    /// <summary>The pending request, cleared as it is read.</summary>
    public static bool TryTakeMissionMode(out bool missionMode)
    {
        missionMode = requestedMissionMode;
        if (!hasRequest)
        {
            return false;
        }

        hasRequest = false;
        return true;
    }

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        hasRequest = false;
        requestedMissionMode = true;
    }
}
