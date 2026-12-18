using System;
using System.Collections;
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
using System.Threading;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;
#endif
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class RewardedAdManager : MonoBehaviour
    {
        public static RewardedAdManager Instance { get; private set; }
        internal static bool CanSkip => PurchaseManager.Instance?.AdSkip == true;
        public bool IsPrivacyOptionsRequired { get; private set; }
        public event Action PrivacyOptionsChanged;

#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
#if UNITY_IOS
        private const string RewardedAdUnitId = "ca-app-pub-6220135529861385/9318518905";
#else
        private const string RewardedAdUnitId = "ca-app-pub-6220135529861385/1443209952";
#endif
        private const float RetryDelay = 10f;
        private const float CacheLifetime = 55f * 60f;
        private RewardedAd readyAd;
        private RewardedAd showingAd;
        private bool initialized;
        private bool initializing;
        private bool loading;
        private bool adsAllowedByConsent;
        private bool consentBusy;
        private bool retryConsent;
        private float nextConsentAt;
        private int requestGeneration;
        private float nextLoadAt;
        private float expiresAt;
        private float originalTimeScale;
        public bool IsShowing => showingAd != null;
#else
        public bool IsShowing => false;
#endif

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private IEnumerator Start()
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (Instance != this) yield break;
            SaveManager save = GetComponent<SaveManager>();
            if (save == null) yield break;
            // Avoid prompts on the title screen or after a failed save load.
            while (!save.IsInitialized) yield return null;
            // UMP callbacks arrive before MobileAds.Initialize can create this dispatcher.
            MobileAdsEventExecutor.Initialize();
            UpdateConsent();
#endif
            yield break;
        }

        private void Update()
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (readyAd != null && Time.unscaledTime >= expiresAt)
            {
                readyAd.Destroy();
                readyAd = null;
            }
            if (readyAd == null) TryInitializeOrLoad();
#endif
        }

        // completed receives null only after the reward is earned and the ad closes.
        internal bool TryShow(Action<string> completed, out string message)
        {
            if (CanSkip && !IsShowing)
            {
                message = null;
                completed(null);
                return true;
            }
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (IsShowing)
            {
                message = "広告を表示中です。";
                return false;
            }
            if (consentBusy || !adsAllowedByConsent || !ConsentInformation.CanRequestAds())
            {
                if (!consentBusy && retryConsent && Time.unscaledTime >= nextConsentAt)
                    UpdateConsent();
                message = consentBusy
                    ? "広告のプライバシー設定を確認中です。"
                    : retryConsent
                        ? "広告のプライバシー設定を確認できませんでした。通信を確認して、もう一度お試しください。"
                        : "現在のプライバシー設定では広告を利用できません。";
                return false;
            }
            if (readyAd == null || Time.unscaledTime >= expiresAt || !readyAd.CanShowAd())
            {
                readyAd?.Destroy();
                readyAd = null;
                TryInitializeOrLoad();
                message = Time.unscaledTime < nextLoadAt
                    ? "広告を読み込めませんでした。時間をおいてお試しください。"
                    : "広告を準備中です。少し待ってからもう一度お試しください。";
                return false;
            }

            message = null;
            RewardedAd ad = readyAd;
            readyAd = null;
            showingAd = ad;
            originalTimeScale = Time.timeScale;
            Time.timeScale = 0f;

            // Direct AdMob ads deliver the reward before dismissal. The reward
            // callback only sets a flag, as it may run on a native thread.
            int earned = 0;
            ad.OnAdFullScreenContentClosed += () => MobileAdsEventExecutor.ExecuteInUpdate(() =>
                Finish(ad, completed, Volatile.Read(ref earned) == 1 ? null : "広告の視聴が完了していません。"));
            ad.OnAdFullScreenContentFailed += error => MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                Debug.LogWarning("[AdMob] 表示に失敗しました: " + error);
                Finish(ad, completed, "広告を表示できませんでした。もう一度お試しください。");
            });

            try
            {
                ad.Show(_ => Interlocked.Exchange(ref earned, 1));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[AdMob] " + exception.Message, this);
                Finish(ad, completed, "広告を表示できませんでした。もう一度お試しください。");
            }
            return true;
#else
            message = "広告はAndroidとiOSで利用できます。";
            return false;
#endif
        }

        public bool TryShowPrivacyOptions(Action<string> completed, out string message)
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (consentBusy || IsShowing || initializing)
            {
                message = "広告またはプライバシー設定を表示中です。";
                return false;
            }
            if (!IsPrivacyOptionsRequired)
            {
                message = "現在表示できる広告のプライバシー設定はありません。";
                return false;
            }

            // An ad loaded with previous choices must not be shown afterward.
            consentBusy = true;
            InvalidateAds();
            try
            {
                ConsentForm.ShowPrivacyOptionsForm(error => MobileAdsEventExecutor.ExecuteInUpdate(() =>
                {
                    if (this == null) return;
                    FinishConsent(error?.Message);
                    completed?.Invoke(error == null ? null : "広告のプライバシー設定を開けませんでした。");
                }));
                message = null;
                return true;
            }
            catch (Exception error)
            {
                FinishConsent(error.Message);
                message = "広告のプライバシー設定を開けませんでした。";
                return false;
            }
#else
            message = "広告はAndroidとiOSで利用できます。";
            return false;
#endif
        }

#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
        private void UpdateConsent()
        {
            consentBusy = true;
            retryConsent = false;
            try
            {
                ConsentInformation.Update(new ConsentRequestParameters(), error =>
                    MobileAdsEventExecutor.ExecuteInUpdate(() =>
                    {
                        if (this == null) return;
                        if (error != null)
                        {
                            FinishConsent(error.Message);
                            return;
                        }
                        // Existing ad-free owners can still see previously required privacy options,
                        // but do not need a monetization consent prompt at startup.
                        if (CanSkip)
                        {
                            FinishConsent(null);
                            return;
                        }
                        try
                        {
                            ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                                MobileAdsEventExecutor.ExecuteInUpdate(() =>
                                {
                                    if (this != null) FinishConsent(formError?.Message);
                                }));
                        }
                        catch (Exception formError)
                        {
                            FinishConsent(formError.Message);
                        }
                    }));
            }
            catch (Exception error)
            {
                FinishConsent(error.Message);
            }
        }

        private void FinishConsent(string error)
        {
            consentBusy = false;
            if (error != null)
            {
                Debug.LogWarning("[AdMob] 同意情報を確認できませんでした: " + error, this);
                nextConsentAt = Time.unscaledTime + RetryDelay;
            }

            // UMP may allow prior-session consent when the latest update fails.
            adsAllowedByConsent = ConsentInformation.CanRequestAds();
            retryConsent = error != null && !adsAllowedByConsent;
            bool required = ConsentInformation.PrivacyOptionsRequirementStatus ==
                PrivacyOptionsRequirementStatus.Required;
            if (!adsAllowedByConsent) InvalidateAds();
            if (IsPrivacyOptionsRequired != required)
            {
                IsPrivacyOptionsRequired = required;
                PrivacyOptionsChanged?.Invoke();
            }
        }

        private void InvalidateAds()
        {
            requestGeneration++;
            loading = false;
            readyAd?.Destroy();
            readyAd = null;
            nextLoadAt = 0f;
        }

        private bool MayLoadAds() =>
            !CanSkip && !consentBusy && adsAllowedByConsent && ConsentInformation.CanRequestAds();

        private void TryInitializeOrLoad()
        {
            if (!MayLoadAds() || IsShowing || Time.unscaledTime < nextLoadAt) return;
            if (initialized)
            {
                LoadAd();
                return;
            }
            if (initializing) return;
            initializing = true;
            StartCoroutine(InitializeAfterConsent());
        }

        private IEnumerator InitializeAfterConsent()
        {
#if UNITY_IOS && !UNITY_EDITOR
            // UMP has finished presenting its form; do not overlap the ATT sheet.
            IosTrackingAuthorization.BeginAuthorization();
            yield return new WaitUntil(() => IosTrackingAuthorization.IsReady);
#endif
            if (!MayLoadAds())
            {
                initializing = false;
                yield break;
            }

            try
            {
                MobileAds.Initialize(status => MobileAdsEventExecutor.ExecuteInUpdate(() =>
                {
                    if (this == null) return;
                    initializing = false;
                    initialized = status != null;
                    if (!initialized) HandleAdInitializationFailure(null);
                }));
            }
            catch (Exception error)
            {
                HandleAdInitializationFailure(error.Message);
            }
            yield break;
        }

        private void HandleAdInitializationFailure(string error)
        {
            initializing = false;
            nextLoadAt = Time.unscaledTime + RetryDelay;
            Debug.LogWarning("[AdMob] 初期化に失敗しました: " + error, this);
        }

        private void LoadAd()
        {
            if (!initialized || !MayLoadAds() || loading || readyAd != null ||
                IsShowing || Time.unscaledTime < nextLoadAt) return;

            loading = true;
            int generation = requestGeneration;
            try
            {
                RewardedAd.Load(RewardedAdUnitId, new AdRequest(), (ad, error) =>
                    MobileAdsEventExecutor.ExecuteInUpdate(() =>
                    {
                        if (this == null || generation != requestGeneration)
                        {
                            ad?.Destroy();
                            return;
                        }

                        loading = false;
                        if (!MayLoadAds() || error != null || ad == null)
                        {
                            ad?.Destroy();
                            if (error != null || ad == null) HandleAdLoadFailure(error?.ToString());
                            return;
                        }

                        readyAd = ad;
                        expiresAt = Time.unscaledTime + CacheLifetime;
                    }));
            }
            catch (Exception error)
            {
                HandleAdLoadFailure(error.Message);
            }
        }

        private void HandleAdLoadFailure(string error)
        {
            loading = false;
            nextLoadAt = Time.unscaledTime + RetryDelay;
            Debug.LogWarning("[AdMob] 読み込みに失敗しました: " + error, this);
        }

        private void Finish(RewardedAd ad, Action<string> completed, string message)
        {
            if (this == null || showingAd != ad) return;
            showingAd = null;
            Time.timeScale = originalTimeScale;
            ad.Destroy();
            try { completed(message); }
            finally { LoadAd(); }
        }
#endif

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (IsShowing) Time.timeScale = originalTimeScale;
            showingAd?.Destroy();
            showingAd = null;
            readyAd?.Destroy();
            readyAd = null;
#endif
        }
    }
}
