using Spine;
using Spine.Unity;
using UnityEngine;

// The panel owns the animation and its transitions. This component only follows track 0.
[DisallowMultipleComponent, RequireComponent(typeof(SkeletonGraphic))]
public sealed class UISpineSound : MonoBehaviour
{
    [SerializeField] private string masterVolume = "RTPC_Volume_Master";
    [SerializeField] private string effectsVolume = "RTPC_Volume_SFX";

    private SkeletonGraphic graphic;
    private TrackEntry previous;
    private float previousTime;
    private AudioSource playing;
    private AudioListener fallback;
    private float baseVolume;
    private float nextVolumeCheck;

    private void Awake()
    {
        graphic = GetComponent<SkeletonGraphic>();
    }

    private void LateUpdate()
    {
        var track = graphic && graphic.isActiveAndEnabled && graphic.IsValid
            ? graphic.AnimationState?.GetCurrent(0) : null;
        if (track == null || track.Animation == null)
        {
            if (previous != null) ClearPlayback();
            return;
        }

        // Spine pools entries. A rewind also counts as a fresh entrance.
        if (track != previous || track.TrackTime < previousTime)
        {
            StopCue();
            previous = track;
            StartCue(track);
        }
        previousTime = track.TrackTime;

        if (playing && Time.unscaledTime >= nextVolumeCheck)
            ApplyVolume();
    }

    private void StartCue(TrackEntry track)
    {
        var child = transform.Find("sfx_" + track.Animation.Name);
        if (!child || child.CompareTag("EditorOnly") || !child.TryGetComponent(out AudioSource source)
            || !source.isActiveAndEnabled || !source.clip || source.clip.length <= 0f) return;

        float position = track.TrackTime;
        if (!source.loop && position >= source.clip.length) return;
        EnsureListener();
        playing = source;
        baseVolume = source.volume;
        ApplyVolume();
        source.timeSamples = (int)(position * source.clip.frequency) % source.clip.samples;
        source.Play();
    }

    private void ApplyVolume()
    {
        nextVolumeCheck = Time.unscaledTime + 0.2f;
        float gain = 1f;
        if (AkSoundEngine.IsInitialized())
            gain = Volume(masterVolume) * Volume(effectsVolume);
        playing.volume = baseVolume * gain;
    }

    private static float Volume(string parameter)
    {
        if (string.IsNullOrEmpty(parameter)) return 1f;
        int type = (int)AkQueryRTPCValue.RTPCValue_Global;
        var result = AkSoundEngine.GetRTPCValue(parameter, null, AkSoundEngine.AK_INVALID_PLAYING_ID,
            out float value, ref type);
        return result == AKRESULT.AK_Success && type == (int)AkQueryRTPCValue.RTPCValue_Global
            ? Mathf.Clamp01(value / 100f) : 1f;
    }

    private void EnsureListener()
    {
        // A Wwise listener alone cannot audition a native Unity AudioSource.
        if (fallback && fallback.isActiveAndEnabled) return;
        foreach (var listener in FindObjectsOfType<AudioListener>())
            if (listener.isActiveAndEnabled) return;
        if (!fallback) fallback = gameObject.AddComponent<AudioListener>();
        fallback.enabled = true;
    }

    private void StopCue()
    {
        if (!playing) return;
        playing.Stop();
        playing.volume = baseVolume;
        playing = null;
    }

    private void OnDisable() => ClearPlayback();

    private void ClearPlayback()
    {
        StopCue();
        previous = null;
        previousTime = 0f;
        if (fallback) fallback.enabled = false;
    }
}
