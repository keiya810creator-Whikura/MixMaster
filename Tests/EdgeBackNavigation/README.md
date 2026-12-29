# Edge-back navigation

Left-edge single-finger swipe (mobile; mouse drag in Unity Editor) invokes exactly one explicitly bound, visible Close/Back/Cancel button. Starts within 4.5% of screen width, excluding the upper/lower 5.5%; minimum rightward travel 16% of width, final horizontal/vertical ratio 1.6, vertical deviation at most 18% of width; 0.04–1.25s. Vertical-first, leftward, multitouch, canceled, rotated, text-entry and focus-loss gestures are rejected. No active-target lookup when the pointer is idle; raycasts only on edge-start and release. Existing button logic is kept, including sheet close animation, facility movement unlock, and cancel behavior.

## Device and Editor checks (disposable save)

- Walk in field and town; left-edge movement cannot leave a screen or stop battle. Drag the joystick and a slider, tap item buttons, type into a filter box, and vertically scroll a list: no back or other unintended actions.
- Open each major menu (monster/equipment/material/items, status, skill menu/list, preset, farm, encyclopedia and settings), start at left edge and swipe right. Check one visible menu closes, not the whole navigation chain. Mid-screen, short/vertical/left swipes must do nothing.
- Open monster/equipment detail; edge swipe closes just the sheet, second swipe closes inventory. Repeat for selection notebook and borrowed monster detail, confirming inventory is not opened and the notebook page remains. Test existing vertical sheet dismiss, backdrop tap and close button.
- Open a nested filter, enhancement, comparison, nickname, family, appearance, or confirmation; edge swipe cancels/returns one level, never confirms a sale, purchase or breeding. No underlying screen should close through a blocking dialog. Repeat from other settings submenu and delivery equipment detail; Back should take priority over Close.
- Open village facility via normal/fast-travel path; gesture closes it through the existing router so movement and joystick resume. Raid reception can close; during a raid the gesture must not retreat. Death, reward claim and dungeon result remain explicit actions.
- Open a different panel during a held swipe; release must not close the replacement. Repeat with multi-touch and app interruption. Test iPhone XS and a larger iPhone in safe area; Android OS gesture navigation may consume edge touches before Unity.

This checklist requires actual device/Play Mode testing; Roslyn diagnostics are not UI interaction evidence.
