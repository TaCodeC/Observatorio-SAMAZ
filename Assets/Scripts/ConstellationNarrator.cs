using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the recorded narration of a panel tab. A recording in Resources/Narration/&lt;id&gt; wins;
/// otherwise a synthetic placeholder in Resources/Narration/Placeholder/&lt;id&gt; is used, made with
/// Tools/generate_placeholder_narration.py for testing only (it is not committed).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class ConstellationNarrator : MonoBehaviour
{
    private const string RecordingFolder = "Narration/";
    private const string PlaceholderFolder = "Narration/Placeholder/";

    [Tooltip("Volumen de la voz; la narración no es espacial para que se entienda igual hacia donde se mire.")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.9f;

    private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>();
    private AudioSource audioSource;
    private string currentClipId = string.Empty;

    public bool IsPlaying => audioSource != null && audioSource.isPlaying;
    public string CurrentClipId => IsPlaying ? currentClipId : string.Empty;

    private void Awake()
    {
        EnsureAudioSource();
    }

    public bool HasClip(string clipId)
    {
        return LoadClip(clipId) != null;
    }

    public bool TryPlay(string clipId)
    {
        AudioClip clip = LoadClip(clipId);
        if (clip == null)
        {
            return false;
        }

        EnsureAudioSource();
        audioSource.Stop();
        audioSource.clip = clip;
        audioSource.volume = volume;
        audioSource.Play();
        currentClipId = clipId;
        return true;
    }

    /// <summary>Starts the clip, or stops it when that same clip is already playing.</summary>
    public bool Toggle(string clipId)
    {
        if (IsPlaying && currentClipId == clipId)
        {
            Stop();
            return false;
        }

        return TryPlay(clipId);
    }

    public void Stop()
    {
        if (audioSource != null)
        {
            audioSource.Stop();
        }

        currentClipId = string.Empty;
    }

    private AudioClip LoadClip(string clipId)
    {
        if (string.IsNullOrWhiteSpace(clipId))
        {
            return null;
        }

        if (clipCache.TryGetValue(clipId, out AudioClip cached))
        {
            return cached;
        }

        AudioClip clip = FindClip(clipId);
        clipCache[clipId] = clip;
        return clip;
    }

    /// <summary>
    /// The recording for <paramref name="clipId"/>, or its synthetic placeholder, or null. Missions
    /// use it too, with their own audio source, so a card being read is not cut off by them.
    /// </summary>
    public static AudioClip FindClip(string clipId)
    {
        if (string.IsNullOrWhiteSpace(clipId))
        {
            return null;
        }

        AudioClip clip = Resources.Load<AudioClip>(RecordingFolder + clipId);
        return clip != null ? clip : Resources.Load<AudioClip>(PlaceholderFolder + clipId);
    }

    private void EnsureAudioSource()
    {
        if (audioSource != null)
        {
            return;
        }

        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
    }
}
