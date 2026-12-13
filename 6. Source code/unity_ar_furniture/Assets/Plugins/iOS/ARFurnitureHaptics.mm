#import <UIKit/UIKit.h>

extern "C" {
    void ARFurniture_TriggerImpactHaptic(int style) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (@available(iOS 10.0, *)) {
                UIImpactFeedbackStyle s = UIImpactFeedbackStyleLight;
                if (style == 1) s = UIImpactFeedbackStyleMedium;
                else if (style == 2) s = UIImpactFeedbackStyleHeavy;
                UIImpactFeedbackGenerator* gen = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
                [gen prepare];
                [gen impactOccurred];
            }
        });
    }

    void ARFurniture_TriggerNotificationHaptic(int type) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (@available(iOS 10.0, *)) {
                UINotificationFeedbackType t = UINotificationFeedbackTypeSuccess;
                if (type == 1) t = UINotificationFeedbackTypeWarning;
                else if (type == 2) t = UINotificationFeedbackTypeError;
                UINotificationFeedbackGenerator* gen = [[UINotificationFeedbackGenerator alloc] init];
                [gen prepare];
                [gen notificationOccurred:t];
            }
        });
    }
}
