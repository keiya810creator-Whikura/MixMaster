#import <AppTrackingTransparency/AppTrackingTransparency.h>
#import <UIKit/UIKit.h>
#include <atomic>

namespace {
    std::atomic_bool trackingAuthorizationReady{false};
    // These two values are only accessed on the main queue.
    bool requestInProgress = false;
    id activationObserver = nil;

    void StopObservingActivation() {
        [NSNotificationCenter.defaultCenter removeObserver:activationObserver];
        activationObserver = nil;
    }

    void RequestTrackingWhenActive() {
        if (requestInProgress ||
            UIApplication.sharedApplication.applicationState != UIApplicationStateActive) {
            return;
        }

        if (ATTrackingManager.trackingAuthorizationStatus != ATTrackingManagerAuthorizationStatusNotDetermined) {
            trackingAuthorizationReady = true;
            StopObservingActivation();
            return;
        }

        requestInProgress = true;
        [ATTrackingManager requestTrackingAuthorizationWithCompletionHandler:^(ATTrackingManagerAuthorizationStatus status) {
            dispatch_async(dispatch_get_main_queue(), ^{
                requestInProgress = false;
                trackingAuthorizationReady = true;
                // An interrupted permission sheet can be retried on the next activation.
                if (status != ATTrackingManagerAuthorizationStatusNotDetermined) {
                    StopObservingActivation();
                }
            });
        }];
    }
}

extern "C" void MixMaster_BeginTrackingAuthorization() {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (activationObserver != nil) return;
        activationObserver = [NSNotificationCenter.defaultCenter
            addObserverForName:UIApplicationDidBecomeActiveNotification
                        object:nil
                         queue:nil
                    usingBlock:^(NSNotification *notification) {
            RequestTrackingWhenActive();
        }];
        RequestTrackingWhenActive();
    });
}

extern "C" int MixMaster_TrackingAuthorizationReady() {
    return trackingAuthorizationReady.load() ? 1 : 0;
}
