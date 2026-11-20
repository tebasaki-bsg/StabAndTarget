using UnityEngine;
using Modding;

namespace StaTSpace
{
    /// <summary>
    /// ロック中の音（ループ、最大 8 つ）、ロック完了の音（単発）、被ミサイル警告の音（周期的な単発）。
    /// </summary>
    internal sealed class StaTSoundController : MonoBehaviour
    {
        internal static StaTSoundController Instance { get; private set; }

        private const int LoopChannels = 8;

        private AudioSource[] loopSources;
        private AudioSource oneShotSource;
        private AudioSource alertSource;

        private ModAudioClip lockingClip;
        private ModAudioClip lockedClip;
        private ModAudioClip alertClip;

        private float nextAlertTime;
        private bool alertWasActive;

        private void Awake()
        {
            Instance = this;

            //音の素材は読み込みが遅れることがあるので、鳴らすときに取り出す
            lockingClip = ModResource.GetAudioClip("Locking");
            lockedClip = ModResource.GetAudioClip("Locked");
            alertClip = ModResource.GetAudioClip("Alert");

            oneShotSource = CreateSource();
            alertSource = CreateSource();
            loopSources = new AudioSource[LoopChannels];
            for (int i = 0; i < LoopChannels; i++)
            {
                loopSources[i] = CreateSource();
                loopSources[i].loop = true;
            }
        }

        private AudioSource CreateSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        /// <summary>鳴らしているロック中の音の数を、ロック準備中の数（最大 8）に合わせる。変化が無ければ何もしない。</summary>
        internal static void SetLockingCount(int count)
        {
            if (Instance == null) return;
            var sources = Instance.loopSources;
            int target = Mathf.Clamp(count, 0, LoopChannels);

            int playing = 0;
            for (int i = 0; i < LoopChannels; i++)
            {
                if (sources[i].isPlaying) playing++;
            }
            if (playing == target) return;

            AudioClip clip = Clip(Instance.lockingClip);
            for (int i = 0; i < LoopChannels && playing != target; i++)
            {
                if (playing < target && !sources[i].isPlaying && clip != null)
                {
                    sources[i].clip = clip;
                    sources[i].Play();
                    playing++;
                }
                else if (playing > target && sources[i].isPlaying)
                {
                    sources[i].Stop();
                    playing--;
                }
            }
        }

        internal static void PlayLocked()
        {
            if (Instance == null) return;
            AudioClip clip = Clip(Instance.lockedClip);
            if (clip != null) Instance.oneShotSource.PlayOneShot(clip);
        }

        internal static void ChangeVolume(float volume)
        {
            if (Instance == null) return;
            Instance.oneShotSource.volume = volume;
            Instance.alertSource.volume = volume;
            for (int i = 0; i < LoopChannels; i++)
            {
                Instance.loopSources[i].volume = volume;
            }
        }

        internal static void StopAll()
        {
            if (Instance == null) return;
            for (int i = 0; i < LoopChannels; i++)
            {
                Instance.loopSources[i].Stop();
            }
            Instance.alertSource.Stop();
            Instance.alertWasActive = false;
        }

        /// <summary>被ミサイル警告の音。周期は実時間で数える（UI が OFF でも鳴らす）。</summary>
        private void Update()
        {
            if (!StaTSim.IsSimulating || !StaTAlert.IsActive)
            {
                alertWasActive = false;
                return;
            }

            float now = Time.unscaledTime;
            float interval = StaTAlert.Interval;

            if (!alertWasActive)
            {
                alertWasActive = true;
                nextAlertTime = now;   //警告が始まったらすぐ鳴らす
            }
            else if (nextAlertTime - now > interval)
            {
                nextAlertTime = now + interval;   //周期が短くなったら、次に鳴るまでの残り時間もすぐ縮める
            }

            if (now >= nextAlertTime)
            {
                AudioClip clip = Clip(alertClip);
                if (clip != null) alertSource.PlayOneShot(clip);
                nextAlertTime = now + interval;
            }
        }

        private static AudioClip Clip(ModAudioClip resource)
        {
            return resource != null ? resource.AudioClip : null;
        }
    }

    /// <summary>被ミサイル警告の状態。利用側 Mod が周期を報告し、0.2 秒途切れたら止まる。</summary>
    internal static class StaTAlert
    {
        private const float Window = 0.2f;   //[s, 実時間]

        private static float lastReportTime = -1f;
        private static float bestTime = -1f;
        private static float bestInterval;

        internal static void Report(float interval)
        {
            float now = Time.unscaledTime;
            //直近 0.2 秒の中で一番短い周期を使う
            if (now - bestTime > Window || interval <= bestInterval)
            {
                bestInterval = interval;
                bestTime = now;
            }
            lastReportTime = now;
        }

        internal static bool IsActive
        {
            get { return lastReportTime >= 0f && Time.unscaledTime - lastReportTime <= Window; }
        }

        internal static float Interval
        {
            get { return bestInterval; }
        }

        internal static void Reset()
        {
            lastReportTime = -1f;
            bestTime = -1f;
            bestInterval = 0f;
        }
    }
}
