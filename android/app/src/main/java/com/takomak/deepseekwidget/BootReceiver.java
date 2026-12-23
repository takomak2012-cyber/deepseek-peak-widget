package com.takomak.deepseekwidget;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** После перезагрузки/смены времени перерисовывает виджет и ставит будильник. */
public class BootReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context context, Intent intent) {
        try {
            DeepSeekWidgetProvider.updateAllWidgets(context);
        } catch (Throwable ignored) {
        }
    }
}
