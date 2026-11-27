using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

[Serializable]
public struct SceneMusicEntry
{
    [Tooltip("The exact name of the scene (as it appears in Build Settings).")]
    public string sceneName;

    [Tooltip("The music track to play when this scene loads. Leave empty to stop music.")]
    public AudioClip musicClip;

    [Tooltip("The ambient track to play when this scene loads. Leave empty to stop ambient.")]
    public AudioClip ambientClip;

    [Tooltip("Crossfade duration in seconds.")]
    public float fadeDuration;
}

public class MusicManager : MonoBehaviour, IPersistentManagedService
{
    public static MusicManager Instance { get; private set; }
    public bool IsInitialized { get; private set; }
    public bool IsSubscribed => isSubscribed;

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource ambientSource;

    private const int MUSIC_VOLUME_MAX = 10;

    private static float musicTime;
    private static int musicVolume = 4;
    private static int previousMusicVolume = 4;
    private const string PREF_KEY = "MusicVolume";
    private const string PREV_PREF_KEY = "PreviousMusicVolume";

    public event EventHandler OnMusicVolumeChanged;

    [Header("Mixer Routing")]
    [SerializeField] private AudioMixer audioMixer;
    [SerializeField] private AudioMixerGroup musicMixerGroup;
    [SerializeField] private string musicVolumeParam = "MusicVolume";

    [Header("Scene Music (assign clips per scene — no code needed!)")]
    [SerializeField] private SceneMusicEntry[] sceneMusicEntries;

    private Coroutine musicCrossfadeCoroutine;
    private Coroutine ambientCrossfadeCoroutine;
    private bool isInitializing;
    private bool isSubscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
        musicTime = 0f;
        musicVolume = 4;
        previousMusicVolume = 4;
    }

    private void Awake()
    {
        if (PersistentRoot.HasPersistentRootAncestor(this))
            return;

        if (Instance != null && !ReferenceEquals(Instance, this))
        {
            Instance.AdoptMissingReferencesFrom(this);
            PersistentRoot.DestroyDuplicateComponentOrGameObject(this, destroyGameObjectWhenStandalone: true);
            return;
        }

        RegisterSingletonInstance();
        if (Application.isPlaying && transform.parent == null)
            DontDestroyOnLoad(gameObject);

        InitializeService();
    }

    public void RegisterSingletonInstance()
    {
        if (Instance == null || ReferenceEquals(Instance, this))
            Instance = this;
    }

    public void InitializeService()
    {
        if (IsInitialized || isInitializing)
            return;

        isInitializing = true;
        musicVolume = Mathf.Clamp(PlayerPrefs.GetInt(PREF_KEY, 4), 0, MUSIC_VOLUME_MAX);
        int defaultPrev = musicVolume > 0 ? musicVolume : 4;
        previousMusicVolume = Mathf.Clamp(PlayerPrefs.GetInt(PREV_PREF_KEY, defaultPrev), 1, MUSIC_VOLUME_MAX);

        if (musicMixerGroup != null)
        {
            if (musicSource != null) musicSource.outputAudioMixerGroup = musicMixerGroup;
            if (ambientSource != null) ambientSource.outputAudioMixerGroup = musicMixerGroup;
        }

        if (musicSource != null)
            musicSource.time = musicTime;

        IsInitialized = true;
        isInitializing = false;

        if (isActiveAndEnabled)
            AttachRuntimeListeners();

        ApplyMixerVolume();

        if (Application.isPlaying && isActiveAndEnabled)
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void OnEnable()
    {
        if (!IsInitialized)
            return;

        AttachRuntimeListeners();
    }

    private void OnDisable()
    {
        DetachRuntimeListeners();
    }

    private void AttachRuntimeListeners()
    {
        if (isSubscribed)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        isSubscribed = true;
    }

    private void DetachRuntimeListeners()
    {
        if (!isSubscribed)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        isSubscribed = false;
    }

    public void AdoptMissingReferencesFrom(MusicManager donor)
    {
        if (donor == null || ReferenceEquals(donor, this))
            return;

        bool mixerAdopted = false;
        if (audioMixer == null && donor.audioMixer != null)
        {
            audioMixer = donor.audioMixer;
            mixerAdopted = true;
        }

        if (musicMixerGroup == null && donor.musicMixerGroup != null)
        {
            musicMixerGroup = donor.musicMixerGroup;
            if (musicSource != null) musicSource.outputAudioMixerGroup = musicMixerGroup;
            if (ambientSource != null) ambientSource.outputAudioMixerGroup = musicMixerGroup;
        }

        if (string.IsNullOrWhiteSpace(musicVolumeParam) && !string.IsNullOrWhiteSpace(donor.musicVolumeParam))
        {
            musicVolumeParam = donor.musicVolumeParam;
            mixerAdopted = true;
        }

        if (mixerAdopted)
            ApplyMixerVolume();

        bool entriesAdopted = false;
        if (donor.sceneMusicEntries != null && donor.sceneMusicEntries.Length > 0)
        {
            if (sceneMusicEntries == null || sceneMusicEntries.Length == 0)
            {
                sceneMusicEntries = (SceneMusicEntry[])donor.sceneMusicEntries.Clone();
                entriesAdopted = true;
            }
            else
            {
                var merged = new List<SceneMusicEntry>(sceneMusicEntries);
                for (int i = 0; i < donor.sceneMusicEntries.Length; i++)
                {
                    SceneMusicEntry donorEntry = donor.sceneMusicEntries[i];
                    if (string.IsNullOrWhiteSpace(donorEntry.sceneName))
                        continue;

                    int existingIndex = -1;
                    for (int j = 0; j < merged.Count; j++)
                    {
                        if (string.Equals(merged[j].sceneName, donorEntry.sceneName, StringComparison.Ordinal))
                        {
                            existingIndex = j;
                            break;
                        }
                    }

                    if (existingIndex < 0)
                    {
                        merged.Add(donorEntry);
                        entriesAdopted = true;
                    }
                    else
                    {
                        SceneMusicEntry existing = merged[existingIndex];
                        bool updated = false;
                        if (existing.musicClip == null && donorEntry.musicClip != null)
                        {
                            existing.musicClip = donorEntry.musicClip;
                            updated = true;
                        }
                        if (existing.ambientClip == null && donorEntry.ambientClip != null)
                        {
                            existing.ambientClip = donorEntry.ambientClip;
                            updated = true;
                        }
                        if (existing.fadeDuration <= 0f && donorEntry.fadeDuration > 0f)
                        {
                            existing.fadeDuration = donorEntry.fadeDuration;
                            updated = true;
                        }
                        if (updated)
                        {
                            merged[existingIndex] = existing;
                            entriesAdopted = true;
                        }
                    }
                }

                if (entriesAdopted)
                    sceneMusicEntries = merged.ToArray();
            }
        }

        if (entriesAdopted && isActiveAndEnabled && (musicSource == null || !musicSource.isPlaying))
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        DetachRuntimeListeners();
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (sceneMusicEntries == null)
            return;

        foreach (var entry in sceneMusicEntries)
        {
            if (entry.sceneName != scene.name) continue;

            float fade = entry.fadeDuration > 0f ? entry.fadeDuration : 0.5f;

            if (entry.musicClip != null)
                PlayMusicClip(entry.musicClip, fade);
            else
                StopMusic(fade);

            if (entry.ambientClip != null)
                PlayAmbientClip(entry.ambientClip, fade);
            else
                StopAmbient(fade);

            return;
        }
    }

    private void Start()
    {
        if (!IsInitialized)
            return;

        ApplyMixerVolume();

        if (musicCrossfadeCoroutine == null && musicSource != null)
            musicSource.volume = 1f;

        if (ambientCrossfadeCoroutine == null && ambientSource != null)
            ambientSource.volume = 1f;

        if (Application.isPlaying)
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void Update()
    {
        if (musicSource != null && musicSource.isPlaying)
            musicTime = musicSource.time;
    }

    // ------------------------------------------------------------------ //
    //  Public API — clip-based (used by scene auto-play and external code) //
    // ------------------------------------------------------------------ //

    public void PlayMusicClip(AudioClip clip, float fadeDuration = 0.5f)
    {
        if (clip == null || musicSource == null || (musicSource.clip == clip && musicSource.isPlaying))
            return;

        if (musicCrossfadeCoroutine != null)
            StopCoroutine(musicCrossfadeCoroutine);

        musicCrossfadeCoroutine = StartCoroutine(AnimateCrossfade(musicSource, clip, fadeDuration, isMusic: true));
    }

    public void PlayAmbientClip(AudioClip clip, float fadeDuration = 0.5f)
    {
        if (clip == null || ambientSource == null || (ambientSource.clip == clip && ambientSource.isPlaying))
            return;

        if (ambientCrossfadeCoroutine != null)
            StopCoroutine(ambientCrossfadeCoroutine);

        ambientCrossfadeCoroutine = StartCoroutine(AnimateCrossfade(ambientSource, clip, fadeDuration, isMusic: false));
    }

    public void StopMusic(float fadeDuration = 0.5f)
    {
        if (musicSource == null)
            return;

        if (musicCrossfadeCoroutine != null) StopCoroutine(musicCrossfadeCoroutine);
        musicCrossfadeCoroutine = StartCoroutine(FadeOutAndStop(musicSource, fadeDuration));
    }

    public void StopAmbient(float fadeDuration = 0.5f)
    {
        if (ambientSource == null)
            return;

        if (ambientCrossfadeCoroutine != null) StopCoroutine(ambientCrossfadeCoroutine);
        ambientCrossfadeCoroutine = StartCoroutine(FadeOutAndStop(ambientSource, fadeDuration));
    }

    // ------------------------------------------------------------------ //
    //  Coroutines                                                         //
    // ------------------------------------------------------------------ //

    private IEnumerator AnimateCrossfade(AudioSource source, AudioClip nextTrack, float fadeDuration, bool isMusic)
    {
        if (source == null)
            yield break;

        float halfDuration = fadeDuration / 2f;
        float startVolume = source.volume;
        float elapsed = 0f;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            source.volume = Mathf.Lerp(startVolume, 0f, elapsed / halfDuration);
            yield return null;
        }
        source.volume = 0f;

        source.clip = nextTrack;
        if (isMusic) musicTime = 0f;
        source.Play();

        elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            source.volume = Mathf.Lerp(0f, 1f, elapsed / halfDuration);
            yield return null;
        }
        source.volume = 1f;

        if (isMusic) musicCrossfadeCoroutine = null;
        else ambientCrossfadeCoroutine = null;
    }

    private IEnumerator FadeOutAndStop(AudioSource source, float fadeDuration)
    {
        if (source == null)
            yield break;

        float startVolume = source.volume;
        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            source.volume = Mathf.Lerp(startVolume, 0f, elapsed / fadeDuration);
            yield return null;
        }
        source.volume = 0f;
        source.Stop();
        source.clip = null;
    }

    // ------------------------------------------------------------------ //
    //  Volume control                                                      //
    // ------------------------------------------------------------------ //

    public void SetMusicVolume(int newVolume)
    {
        musicVolume = Mathf.Clamp(newVolume, 0, MUSIC_VOLUME_MAX);
        ApplyMixerVolume();
        OnMusicVolumeChanged?.Invoke(this, EventArgs.Empty);
    }

    public int GetPreviousMusicVolume()
    {
        return previousMusicVolume > 0 ? previousMusicVolume : 4;
    }

    public void SetPreviousMusicVolume(int newVolume)
    {
        previousMusicVolume = Mathf.Clamp(newVolume, 1, MUSIC_VOLUME_MAX);
    }

    public void SaveVolume()
    {
        PlayerPrefs.SetInt(PREF_KEY, musicVolume);
        PlayerPrefs.SetInt(PREV_PREF_KEY, GetPreviousMusicVolume());
        PlayerPrefs.Save();
    }

    private void ApplyMixerVolume()
    {
        if (audioMixer != null)
        {
            float normalizedVolume = GetMusicVolumeNormalized();
            float dbValue = Mathf.Log10(Mathf.Max(0.0001f, normalizedVolume)) * 20f;
            audioMixer.SetFloat(musicVolumeParam, dbValue);
        }
    }

    public int GetMusicVolume() => musicVolume;
    public float GetMusicVolumeNormalized() => (float)musicVolume / MUSIC_VOLUME_MAX;

    public bool OwnsAudioSource(AudioSource source)
    {
        return source != null && (source == musicSource || source == ambientSource);
    }

    public void DuckMusic(bool isDucking)
    {
        if (musicSource == null)
            return;

        float targetVolume = isDucking ? 0.3f : 1f;
        musicSource.DOKill();
        musicSource.DOFade(targetVolume, 0.5f).SetUpdate(true).SetLink(gameObject);
    }
}
