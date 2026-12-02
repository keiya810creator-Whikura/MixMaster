package com.whikura.mixmaster;

import android.app.Activity;
import android.util.Log;
import androidx.annotation.Keep;
import com.google.android.play.core.review.ReviewManager;
import com.google.android.play.core.review.ReviewManagerFactory;

@Keep // Called from Unity through JNI.
public final class MixMasterReview {
    private static final String TAG = "MixMasterReview";

    private MixMasterReview() {}

    public static void request(Activity activity) {
        activity.runOnUiThread(() -> {
            if (activity.isFinishing() || activity.isDestroyed() || !activity.hasWindowFocus()) {
                return;
            }

            ReviewManager manager = ReviewManagerFactory.create(activity);
            manager.requestReviewFlow()
                .addOnSuccessListener(info -> {
                    if (activity.isFinishing() || activity.isDestroyed() || !activity.hasWindowFocus()) {
                        return;
                    }

                    manager.launchReviewFlow(activity, info)
                        .addOnFailureListener(error -> Log.w(TAG, "Could not launch review flow.", error));
                })
                .addOnFailureListener(error -> Log.w(TAG, "Could not request review flow.", error));
        });
    }
}
