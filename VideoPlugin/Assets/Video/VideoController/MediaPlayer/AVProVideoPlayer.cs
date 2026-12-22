/********************************************************************
生成日期:	1:11:2020 13:16
类    名: 	AVProVideoPlayer
作    者:	HappLI
描    述:	基于AVPro 插件的视频播放组件
*********************************************************************/
#if UNITY_ANDROID && !UNITY_EDITOR
#else
#define USE_AVPRO
#endif
#if USE_AVPRO
using UnityEngine;
using UnityEngine.Video;
using System.IO;
using RenderHeads.Media.AVProVideo;

namespace GameApp.Media
{
    public class AVProVideoPlayer : MonoBehaviour, IMediaPlayer
    {
        private const float OpenTimeoutSeconds = 3.0f;
        private const float UnityFirstFrameTimeoutSeconds = 8.0f;
        private const float MaxWatchdogFrameSeconds = 0.1f;

        public string m_VideoPath;

        public bool m_Loop = false;
        private float m_fSeekTime = 0;

        private bool m_bReadyStarted = false;
        private bool m_bPrepared = false;

        protected int m_iPlayerIndex = -1;

        // State
        private bool m_VideoOpened = false;
        private bool m_bPersistentRoot = false;
        private bool m_bAutoPlay = true;
        private bool m_bFirstFrameReady = false;
        private bool m_bFallbackPending = false;
        private bool m_bUsingUnityFallback = false;
        private bool m_bFailurePending = false;
        private bool m_bAppPaused = false;
        private float m_fOpenElapsed = 0.0f;
        private float m_fUnityElapsed = 0.0f;
        private float m_fDurationOverride = 0.0f;
        private float m_fPlaybackRate = 1.0f;
        private float m_fVolume = 1.0f;

        private float m_DurationMs = 0;

        protected string _playerDescription = string.Empty;
        protected ErrorCode _lastError = ErrorCode.None;
        protected FilterMode _defaultTextureFilterMode = FilterMode.Bilinear;
        protected TextureWrapMode _defaultTextureWrapMode = TextureWrapMode.Clamp;
        protected int _defaultTextureAnisoLevel = 1;

        [SerializeField]
        private MediaPlayerEvent m_events;

        public MediaPlayerEvent Events
        {
            get
            {
                if (m_events == null)
                {
                    m_events = new MediaPlayerEvent();
                }
                return m_events;
            }
        }

        private RenderHeads.Media.AVProVideo.MediaPlayer m_VideoPlayer = null;
        private UnityMediaPlayer m_UnityFallbackPlayer = null;
        AnimationCurve m_AlphaCurve;
        private bool m_bPlaying = false;
        public bool IsUsingUnityFallback { get { return m_bUsingUnityFallback; } }
        //------------------------------------------------------
        public void SetCurveAlpha(AnimationCurve alpha)
        {
            m_AlphaCurve = alpha;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetCurveAlpha(alpha);
        }
        //------------------------------------------------------
        public float GetAlhpa(bool normalTime)
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetAlhpa(normalTime);
            float alhpa = 1;
            if (m_VideoPlayer && m_AlphaCurve != null && IsPlaying())
            {
                if(normalTime)
                {
                    if(GetDurationMs()>0)
                        alhpa = m_AlphaCurve.Evaluate(GetCurrentTimeMs()/GetDurationMs());
                }
                else
                    alhpa = m_AlphaCurve.Evaluate(GetCurrentTimeMs() * 0.001f);
            }
            return alhpa;
        }
        //------------------------------------------------------
        public void Enable(bool bEnable)
        {
            this.enabled = bEnable;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.Enable(bEnable);
        }
        //------------------------------------------------------
        public bool IsEnable()
        {
            return this.enabled;
        }
        //------------------------------------------------------
        public string GetVideoPath()
        {
            return m_VideoPath;
        }
        //------------------------------------------------------
        void OnDestroy()
        {
            Dispose();
        }
        //------------------------------------------------------
        void OnApplicationPause(bool paused)
        {
            m_bAppPaused = paused;
            if (!paused)
            {
                m_fOpenElapsed = 0.0f;
                m_fUnityElapsed = 0.0f;
            }
        }
        //------------------------------------------------------
        void Update()
        {
            if (m_bAppPaused) return;
            if (m_bFailurePending)
            {
                m_bFailurePending = false;
                if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.Error, ErrorCode.LoadFailed);
                return;
            }
            if (!m_VideoOpened) return;
            if (m_bFallbackPending)
            {
                m_bFallbackPending = false;
                StartUnityFallback();
                return;
            }
            if (m_bFirstFrameReady || !m_bAutoPlay) return;

            if (m_bUsingUnityFallback)
            {
                if (m_UnityFallbackPlayer && GetTextureFrameCount() > 0 && GetTexture() != null)
                {
                    NotifyFirstFrameReady("Unity texture available");
                    return;
                }

                m_fUnityElapsed += Mathf.Min(Time.unscaledDeltaTime, MaxWatchdogFrameSeconds);
                if (m_fUnityElapsed >= UnityFirstFrameTimeoutSeconds)
                {
                    Debug.LogErrorFormat("[AVProVideoPlayer] Unity fallback first frame timeout: {0}", m_VideoPath);
                    ScheduleFinalError();
                }
                return;
            }

            if (m_VideoPlayer == null) return;

            if (GetTextureFrameCount() > 0 && GetTexture() != null)
            {
                NotifyFirstFrameReady("texture available");
                return;
            }

            m_fOpenElapsed += Mathf.Min(Time.unscaledDeltaTime, MaxWatchdogFrameSeconds);
            if (m_fOpenElapsed >= OpenTimeoutSeconds)
            {
                HandleOpenFailure("first frame timeout", RenderHeads.Media.AVProVideo.ErrorCode.None);
            }
        }
        //------------------------------------------------------
        public bool OpenVideo(UnityEngine.Video.VideoClip videoClip)
        {
            CloseVideo();
            Debug.LogWarning("Unsupport");
            return false;
        }
        //------------------------------------------------------
        public bool OpenVideoFromFile(string path, bool bPersistentRoot = false, bool bAutoPlay = true, long offset = 0, string httpHeaderJson = null)
        {
            CloseVideo();
            m_VideoPath = path;
            m_bPersistentRoot = bPersistentRoot;
            m_bAutoPlay = bAutoPlay;
            m_bPrepared = false;
            m_bReadyStarted = false;
            m_bFirstFrameReady = false;
            m_bFallbackPending = false;
            m_bUsingUnityFallback = false;
            m_bFailurePending = false;
            m_fOpenElapsed = 0.0f;
            m_fUnityElapsed = 0.0f;
            m_VideoOpened = true;
            OpenNativeMedia();

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.update -= OnEditorUpdate;
                UnityEditor.EditorApplication.update += OnEditorUpdate;
            }
#endif
            return m_VideoOpened;
        }
        //-------------------------------------------------
        void OpenNativeMedia()
        {
            if (!m_VideoOpened) return;

            m_fOpenElapsed = 0.0f;
            m_bPrepared = false;
            m_bReadyStarted = false;
            m_bFirstFrameReady = false;
            m_bPlaying = false;
            m_DurationMs = 0.0f;

            m_VideoPlayer = gameObject.AddComponent<RenderHeads.Media.AVProVideo.MediaPlayer>();
            m_VideoPlayer.AutoOpen = false;
            m_VideoPlayer.Events.AddListener(OnMediaPlayerCallback);
            m_VideoPlayer.Loop = m_Loop;

            Debug.LogFormat("[AVProVideoPlayer] AVPro OpenMedia begin: {0}", m_VideoPath);
            bool opened = m_VideoPlayer.OpenMedia(m_bPersistentRoot ? MediaPathType.RelativeToPersistentDataFolder : MediaPathType.RelativeToStreamingAssetsFolder, m_VideoPath, m_bAutoPlay);
            Debug.LogFormat("[AVProVideoPlayer] AVPro OpenMedia returned {0}: {1}", opened, m_VideoPath);
            if (!opened)
            {
                HandleOpenFailure("OpenMedia returned false", RenderHeads.Media.AVProVideo.ErrorCode.None);
            }
        }
        //-------------------------------------------------
        void HandleOpenFailure(string reason, RenderHeads.Media.AVProVideo.ErrorCode nativeCode)
        {
            if (!m_VideoOpened) return;

            var control = m_VideoPlayer ? m_VideoPlayer.Control : null;
            string message = string.Format("[AVProVideoPlayer] {0}: path={1}, nativeCode={2}, active={3}, metadata={4}, canPlay={5}, playing={6}",
                reason, m_VideoPath, nativeCode, gameObject.activeInHierarchy,
                control != null && control.HasMetaData(), control != null && control.CanPlay(), control != null && control.IsPlaying());
            Debug.LogError(message);
            ReleaseNativePlayer();

#if UNITY_IOS && !UNITY_EDITOR
            if (!m_bFirstFrameReady)
            {
                Debug.LogWarningFormat("[AVProVideoPlayer] Switching to Unity VideoPlayer: {0}", m_VideoPath);
                m_bFallbackPending = true;
                return;
            }
#endif
            ScheduleFinalError();
        }
        //-------------------------------------------------
        void StartUnityFallback()
        {
            if (!m_VideoOpened) return;

            m_bUsingUnityFallback = true;
            m_fUnityElapsed = 0.0f;
            m_bPrepared = false;
            m_bReadyStarted = false;
            GameObject fallbackRoot = new GameObject("UnityVideoPlayer");
            fallbackRoot.transform.SetParent(transform, false);
            var player = fallbackRoot.AddComponent<UnityMediaPlayer>();
            m_UnityFallbackPlayer = player;
            player.AddListener(OnUnityMediaEvent);
            Debug.LogFormat("[AVProVideoPlayer] Unity fallback opening: {0}", m_VideoPath);
            bool opened = player.OpenVideoFromFile(m_VideoPath, m_bPersistentRoot, m_bAutoPlay);
            if (!opened)
            {
                ScheduleFinalError();
                return;
            }
            if (!m_VideoOpened || m_UnityFallbackPlayer != player) return;

            player.SetLooping(m_Loop);
            player.SetCurveAlpha(m_AlphaCurve);
            player.SetPlaybackRate(m_fPlaybackRate);
            player.SetVolume(m_fVolume);
            if (m_fDurationOverride > 0.0f) player.SetDuration(m_fDurationOverride);
            if (m_fSeekTime > 0.0f) player.Seek(m_fSeekTime);
        }
        //-------------------------------------------------
        void OnUnityMediaEvent(IMediaPlayer player, MediaPlayerEvent.EventType type, ErrorCode code)
        {
            if (!m_VideoOpened || player != m_UnityFallbackPlayer) return;

            if (type == MediaPlayerEvent.EventType.Error ||
                (type == MediaPlayerEvent.EventType.Closing && !m_bFirstFrameReady))
            {
                Debug.LogErrorFormat("[AVProVideoPlayer] Unity fallback failed: path={0}, event={1}, code={2}", m_VideoPath, type, code);
                ScheduleFinalError();
                return;
            }
            if (type == MediaPlayerEvent.EventType.FirstFrameReady)
            {
                if (m_bAutoPlay && GetTextureFrameCount() > 0 && GetTexture() != null)
                    NotifyFirstFrameReady("Unity event");
                return;
            }
            if (type == MediaPlayerEvent.EventType.MetaDataReady)
            {
                m_fUnityElapsed = 0.0f;
                m_bPrepared = true;
                m_DurationMs = player.GetDurationMs();
                if (m_fSeekTime > 0.0f) player.Seek(m_fSeekTime);
                if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetVolume(m_fVolume);
            }
            if (type == MediaPlayerEvent.EventType.ReadyToPlay || type == MediaPlayerEvent.EventType.Started)
            {
                m_fUnityElapsed = 0.0f;
                m_bReadyStarted = true;
            }
            if (type == MediaPlayerEvent.EventType.FinishedPlaying || type == MediaPlayerEvent.EventType.Closing)
                m_VideoOpened = false;
            if (m_events != null) m_events.Invoke(this, type, code);
        }
        //-------------------------------------------------
        void ScheduleFinalError()
        {
            ReleaseNativePlayer();
            ReleaseUnityPlayer();
            m_VideoOpened = false;
            m_bFallbackPending = false;
            _lastError = ErrorCode.LoadFailed;
            m_bFailurePending = true;
        }
        //-------------------------------------------------
        void ReleaseUnityPlayer()
        {
            if (m_UnityFallbackPlayer == null) return;
            var player = m_UnityFallbackPlayer;
            m_UnityFallbackPlayer = null;
            player.RemoveListener(OnUnityMediaEvent);
            player.Dispose();
            GameObject fallbackRoot = player.gameObject;
            if (Application.isPlaying) GameObject.Destroy(fallbackRoot);
            else GameObject.DestroyImmediate(fallbackRoot);
        }
        //-------------------------------------------------
        void ReleaseNativePlayer()
        {
            if (m_VideoPlayer == null) return;

            m_VideoPlayer.Events.RemoveListener(OnMediaPlayerCallback);
            var nativePlayer = m_VideoPlayer;
            m_VideoPlayer = null;
            if (Application.isPlaying) GameObject.Destroy(nativePlayer);
            else GameObject.DestroyImmediate(nativePlayer);
        }
        //-------------------------------------------------
        void NotifyFirstFrameReady(string source)
        {
            if (m_bFirstFrameReady) return;

            m_bFirstFrameReady = true;
            SetLooping(m_Loop);
            Debug.LogFormat("[AVProVideoPlayer] First frame ready: path={0}, backend={1}, source={2}", m_VideoPath, m_bUsingUnityFallback ? "Unity" : "AVPro", source);
            if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.FirstFrameReady, ErrorCode.None);
        }
        //-------------------------------------------------
        public void CloseVideo()
        {
            bool wasOpened = m_VideoOpened;
            m_bPlaying = false;
            m_VideoOpened = false;
            m_bFallbackPending = false;
            m_bUsingUnityFallback = false;
            m_bFailurePending = false;
            m_bFirstFrameReady = false;
            m_fOpenElapsed = 0.0f;
            m_fUnityElapsed = 0.0f;
            m_bReadyStarted = false;
            m_bPrepared = false;
            m_Loop = false;
            m_fSeekTime = 0;
            m_fDurationOverride = 0.0f;
            m_fPlaybackRate = 1.0f;
            m_fVolume = 1.0f;

            m_DurationMs = 0.0f;

            _lastError = ErrorCode.None;

            ReleaseNativePlayer();
            ReleaseUnityPlayer();
            m_AlphaCurve = null;
            if (wasOpened && m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.Closing, ErrorCode.None);
        }
        //------------------------------------------------------
        void OnMediaPlayerCallback(RenderHeads.Media.AVProVideo.MediaPlayer player, RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType eventType, RenderHeads.Media.AVProVideo.ErrorCode code)
        {
            if (!m_VideoOpened || player != m_VideoPlayer) return;

            switch(eventType)
            {
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.MetaDataReady:
                    m_fOpenElapsed = 0.0f;
                    m_bPrepared = true;
                    m_DurationMs = (float)(player.Info.GetDuration() * 1000);
                    SetLooping(m_Loop);
                    if (m_fSeekTime > 0) Seek(m_fSeekTime);
                    if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.MetaDataReady, ErrorCode.None);
                    break;
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.ReadyToPlay:
                    m_fOpenElapsed = 0.0f;
                    m_bReadyStarted = true;
                    SetLooping(m_Loop);
                    if (m_fSeekTime > 0) Seek(m_fSeekTime);
                    if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.ReadyToPlay, ErrorCode.None);
                    break;
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.Started:
                    m_fOpenElapsed = 0.0f;
                    m_bReadyStarted = true;
                    m_DurationMs = (float)(player.Info.GetDuration() * 1000);
                    SetLooping(m_Loop);
                    if (m_fSeekTime > 0) Seek(m_fSeekTime);
                    if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.Started, ErrorCode.None);
                    break;
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.FirstFrameReady:
                    if (GetTextureFrameCount() > 0 && GetTexture() != null)
                        NotifyFirstFrameReady("AVPro event");
                    break;
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.FinishedPlaying:
                    if (!m_Loop)
                    {
                        m_bPrepared = false;
                        m_bReadyStarted = false;
                        m_VideoOpened = false;
                        if (m_events != null) m_events.Invoke(this, MediaPlayerEvent.EventType.FinishedPlaying, ErrorCode.None);
                        CloseVideo();
                    }
                    else
                    {
                    }
                    break;
                case RenderHeads.Media.AVProVideo.MediaPlayerEvent.EventType.Error:
                    HandleOpenFailure("AVPro error", code);
                    break;
            }
        }
        //-------------------------------------------------
        void OnPlayerEnded(VideoPlayer source)
        {

        }
        //-------------------------------------------------
        public void SetDuration(float time)
        {
            m_fDurationOverride = time;
            m_DurationMs = time;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetDuration(time);
        }
        //-------------------------------------------------
        public void SetLooping(bool bLooping)
        {
            m_Loop = bLooping;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetLooping(bLooping);
            if (m_VideoPlayer)
            {
                m_VideoPlayer.Loop = bLooping;
            }
        }
        //-------------------------------------------------
        public bool IsLooping()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.IsLooping();
            bool result = false;
            if (m_VideoPlayer)
            {
                result = m_VideoPlayer.Loop;
            }
            return result;
        }
        //-------------------------------------------------
        public bool HasVideo()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.HasVideo();
            bool result = false;
            if (m_VideoPlayer)
            {
                return m_VideoPlayer.Info.HasVideo();
            }
            return result;
        }
        //-------------------------------------------------
        public bool HasAudio()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.HasAudio();
            bool result = false;
            if (m_VideoPlayer)
            {
                return m_VideoPlayer.Info.HasAudio();
            }
            return result;
        }
        //-------------------------------------------------
        public bool HasMetaData()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.HasMetaData();
            bool result = false;
            if (m_DurationMs > 0.0f)
            {
                result = true;

                if (HasVideo())
                {
                    result = true;
                }
            }
            return result;
        }
        //-------------------------------------------------
        public bool CanPlay()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.CanPlay();
            bool result = false;

            if (m_VideoPlayer && m_VideoPlayer.Control!=null)
            {
                result = m_VideoPlayer.Control.CanPlay();
            }
            return result;
        }
        //-------------------------------------------------
        public void Play()
        {
            if (!m_bAutoPlay)
            {
                m_bAutoPlay = true;
                m_fOpenElapsed = 0.0f;
                m_fUnityElapsed = 0.0f;
            }
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.Play();
            if(m_VideoPlayer)
                m_VideoPlayer.Play();
        }
        //-------------------------------------------------
        public void Pause()
        {
            if (!m_bFirstFrameReady) m_bAutoPlay = false;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.Pause();
            if (m_VideoPlayer)
                m_VideoPlayer.Pause();
        }
        //-------------------------------------------------
        public void Stop()
        {
            if (!m_bFirstFrameReady) m_bAutoPlay = false;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.Stop();
            if (m_VideoPlayer)
                m_VideoPlayer.Stop();

        }
        //-------------------------------------------------
        public void Rewind()
        {
            Seek(0.0f);
        }
        //-------------------------------------------------
        public void Seek(float timeMs)
        {
            m_fSeekTime = timeMs;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.Seek(timeMs);
            if (m_VideoPlayer && m_VideoPlayer.Control!=null)
            {
                m_VideoPlayer.Control.Seek((double)(timeMs * 0.001f));
            }
        }
        //-------------------------------------------------
        public void SeekFast(float timeMs)
        {
            Seek(timeMs);
        }
        //-------------------------------------------------
        public float GetCurrentTimeMs()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetCurrentTimeMs();
            float result = 0.0f;
            if (m_VideoPlayer && m_VideoPlayer.Control!=null)
            {
                result = (float)(m_VideoPlayer.Control.GetCurrentTime()*1000);
            }
            return result;
        }
        //-------------------------------------------------
        public float GetCurrentFrameTimeMs()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetCurrentFrameTimeMs();
            float result = 0.0f;
            if (m_VideoPlayer)
            {
                result = GetTextureFrameCount();
            }
            return result;
        }
        //-------------------------------------------------
        public float GetDurationMs()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetDurationMs();
            return m_DurationMs;
        }
        //-------------------------------------------------
        public int GetVideoWidth()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetVideoWidth();
            if (m_VideoPlayer == null) return 0;
            return m_VideoPlayer.Info.GetVideoWidth();
        }
        //-------------------------------------------------
        public int GetVideoHeight()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetVideoHeight();
            if (m_VideoPlayer == null) return 0;
            return m_VideoPlayer.Info.GetVideoHeight();
        }
        //-------------------------------------------------
        public void SetPlaybackRate(float rate)
        {
            m_fPlaybackRate = rate;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetPlaybackRate(rate);
            if (m_VideoPlayer == null || m_VideoPlayer.Control == null) return;
            m_VideoPlayer.Control.SetPlaybackRate(rate);
        }
        //-------------------------------------------------
        public float GetPlaybackRate()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetPlaybackRate();
            float result = 0.0f;
            if (m_VideoPlayer && m_VideoPlayer.Control!=null)
            {
                result = m_VideoPlayer.Control.GetPlaybackRate();
                if (result <= 0) result = 1;

            }
            return result;
        }
        //-------------------------------------------------
        public bool IsPlaying()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.IsPlaying();
            bool result = false;
            if (m_VideoPlayer && m_VideoPlayer.Control!=null)
            {
                if(m_VideoPlayer.Control.IsPlaying() && m_Loop)
                {
                    m_bPlaying = true;
                }
                result = m_VideoPlayer.Control.IsPlaying() || m_bPlaying;
            }
            return result;
        }
        //-------------------------------------------------
        public bool IsPrepared()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.IsPrepared();
            return m_bPrepared;
        }
        //-------------------------------------------------
        public bool IsPaused()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.IsPaused();
            bool result = false;
            if (m_VideoPlayer && m_VideoPlayer.Control != null)
            {
                result = m_VideoPlayer.Control.IsPaused();
            }
            return result;
        }
        //-------------------------------------------------
        public bool IsFinished()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.IsFinished();
            bool result = false;
            if (m_VideoPlayer && m_VideoPlayer.Control != null)
            {
                result = m_VideoPlayer.Control.IsFinished();
            }
            return result;
        }
        //-------------------------------------------------
        public Texture GetTexture(int index = 0)
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetTexture(index);
            Texture result = null;
            if (m_VideoPlayer && m_VideoPlayer.TextureProducer!=null && m_VideoPlayer.TextureProducer.GetTexture()!=null)
            {
                var resamplerTex = m_VideoPlayer.FrameResampler == null || m_VideoPlayer.FrameResampler.OutputTexture == null ? null : m_VideoPlayer.FrameResampler.OutputTexture[index];
                result = m_VideoPlayer.UseResampler ? resamplerTex : m_VideoPlayer.TextureProducer.GetTexture();
            }
            return result;
        }
        //-------------------------------------------------
        public int GetTextureFrameCount()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetTextureFrameCount();
            int result = 0;
            if (m_VideoPlayer && m_VideoPlayer.TextureProducer != null)
            {
                result = m_VideoPlayer.TextureProducer.GetTextureFrameCount();
            }
            return result;
        }
        //-------------------------------------------------
        public bool RequiresVerticalFlip()
        {
            return false;
        }
        //-------------------------------------------------
        public void SetVolume(float volume)
        {
            m_fVolume = volume;
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetVolume(volume);
            if (m_VideoPlayer)
            {
                m_VideoPlayer.AudioVolume = volume;
            }
        }
        //-------------------------------------------------
        public float GetVolume()
        {
            if (m_UnityFallbackPlayer) return m_UnityFallbackPlayer.GetVolume();
            float result = 0.0f;
            if (m_VideoPlayer)
            {
                return m_VideoPlayer.AudioVolume;
            }
            return result;
        }
        //-------------------------------------------------
        public bool PlayerSupportsLinearColorSpace()
        {
            return false;
        }
        //-------------------------------------------------
        public void Dispose()
        {
            m_VideoOpened = false;
            m_bFallbackPending = false;
            m_bFailurePending = false;
            ReleaseNativePlayer();
            ReleaseUnityPlayer();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= OnEditorUpdate;
#endif
        }
        //-------------------------------------------------
#if UNITY_EDITOR
        void OnEditorUpdate()
        {
            Update();
            if (m_VideoPlayer != null) m_VideoPlayer.EditorUpdate();
        }
#endif
        //-------------------------------------------------
        public void RemoveListener(UnityEngine.Events.UnityAction<IMediaPlayer, MediaPlayerEvent.EventType, ErrorCode> pEvent)
        {
            Events.RemoveListener(pEvent);
        }
        //-------------------------------------------------
        public void AddListener(UnityEngine.Events.UnityAction<IMediaPlayer, MediaPlayerEvent.EventType, ErrorCode> pEvent)
        {
            Events.AddListener(pEvent);
        }
        //-------------------------------------------------
        public void SetFlipY(bool bFlipY)
        {
            if (m_UnityFallbackPlayer) m_UnityFallbackPlayer.SetFlipY(bFlipY);
        }
        //-------------------------------------------------
        public bool IsFlipY()
        {
            return m_UnityFallbackPlayer ? m_UnityFallbackPlayer.IsFlipY() : false;
        }
    }
}
#endif
