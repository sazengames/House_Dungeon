// DEMON INCURSION DEMO: plays this scene's music and fades out the previous scene's music.
// Two players are supported:
//  - Game Creator: GC2's AudioManager Music channel (the Music volume option controls it).
//  - Feel Sound Manager: Feel's MMSoundManager Music track (GameSettings pushes the Master and
//    Music volume options to it). The scene needs an MMSoundManager with its settings asset;
//    the demo builder adds one to the hub. It persists across scenes like GC2's AudioManager.
using System.Collections;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Common.Audio;
using UnityEngine;

namespace DemonIncursion.Demo
{
    [AddComponentMenu("Demon Incursion/Demo/Scene Music")]
    public class DemoMusic : MonoBehaviour
    {
        public enum Players
        {
            GameCreator,
            FeelSoundManager
        }

        [SerializeField] private Players m_Player = Players.GameCreator;
        [SerializeField] private AudioClip m_Music;
        [SerializeField] [Range(0f, 1f)] private float m_Volume = 0.8f;
        [SerializeField] private float m_FadeIn = 1.5f;
        [SerializeField] private float m_FadeOutPrevious = 1f;

        private const int FEEL_FIRST_ID = 9100;

        private static AudioClip _playing;
        private static Players _playingWith;
        private static int _feelId;
        private static int _nextFeelId = FEEL_FIRST_ID;

        private void Start()
        {
            if (m_Music != null && _playing == m_Music && _playingWith == m_Player && StillPlaying()) return;

            StopPrevious();

            _playing = m_Music;
            _playingWith = m_Player;
            if (m_Music == null) return;

            if (m_Player == Players.FeelSoundManager) PlayFeel();
            else PlayGameCreator();
        }

        private bool StillPlaying()
        {
            if (m_Player == Players.GameCreator)
            {
                AudioManager audio = AudioManager.Instance;
                return audio != null && audio.Music.IsPlaying(m_Music);
            }

            return MoreMountains.Tools.MMSoundManager.HasInstance && _feelId != 0;
        }

        private void StopPrevious()
        {
            if (_playing == null) return;

            if (_playingWith == Players.GameCreator)
            {
                AudioManager audio = AudioManager.Instance;
                if (audio != null) _ = audio.Music.Stop(_playing, m_FadeOutPrevious);
                return;
            }

            if (_feelId == 0 || !MoreMountains.Tools.MMSoundManager.HasInstance) return;

            int id = _feelId;
            _feelId = 0;
            MoreMountains.Tools.MMSoundManagerSoundFadeEvent.Trigger(
                MoreMountains.Tools.MMSoundManagerSoundFadeEvent.Modes.PlayFade,
                id, m_FadeOutPrevious, 0f, MoreMountains.Tools.MMTweenType.DefaultEaseInCubic);
            StartCoroutine(FreeFeelSoundLater(id, m_FadeOutPrevious));
        }

        private void PlayGameCreator()
        {
            AudioManager audio = AudioManager.Instance;
            if (audio == null) return;
            _ = audio.Music.Play(m_Music, AudioConfigMusic.Create(m_Volume, m_FadeIn), new Args(gameObject));
        }

        private void PlayFeel()
        {
            if (!MoreMountains.Tools.MMSoundManager.HasInstance &&
                FindAnyObjectByType<MoreMountains.Tools.MMSoundManager>() == null)
            {
                Debug.LogWarning("[Demo Music] No Feel MMSoundManager in this scene, so there's no music. " +
                                 "Rebuild the demo, or add an MMSoundManager with its settings asset.");
                return;
            }

            GameSettings.ApplyAudio();

            MoreMountains.Tools.MMSoundManagerPlayOptions options = MoreMountains.Tools.MMSoundManagerPlayOptions.Default;
            options.MmSoundManagerTrack = MoreMountains.Tools.MMSoundManager.MMSoundManagerTracks.Music;
            options.Loop = true;
            options.Persistent = true;
            options.Volume = m_Volume;
            options.ID = _nextFeelId++;
            if (m_FadeIn > 0f)
            {
                options.Fade = true;
                options.FadeInitialVolume = 0f;
                options.FadeDuration = m_FadeIn;
                options.FadeTween = MoreMountains.Tools.MMTweenType.DefaultEaseInCubic;
            }

            AudioSource source = MoreMountains.Tools.MMSoundManagerSoundPlayEvent.Trigger(m_Music, options);
            _feelId = source != null ? options.ID : 0;
            if (source == null) Debug.LogWarning("[Demo Music] Feel's sound manager didn't play the music.");
        }

        private static IEnumerator FreeFeelSoundLater(int id, float delay)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, delay) + 0.1f);
            if (MoreMountains.Tools.MMSoundManager.HasInstance)
                MoreMountains.Tools.MMSoundManagerSoundControlEvent.Trigger(
                    MoreMountains.Tools.MMSoundManagerSoundControlEventTypes.Free, id, null);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _playing = null;
            _feelId = 0;
            _nextFeelId = FEEL_FIRST_ID;
        }
    }
}
