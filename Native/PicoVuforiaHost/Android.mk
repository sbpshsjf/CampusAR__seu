LOCAL_PATH := $(call my-dir)
include $(CLEAR_VARS)
LOCAL_MODULE := PicoVuforiaHost
LOCAL_SRC_FILES := pico_vuforia_host.cpp
LOCAL_C_INCLUDES := $(LOCAL_PATH)/vuforia/include
LOCAL_LDLIBS := -llog -ldl
LOCAL_SHARED_LIBRARIES := VuforiaEngine PicoVuforiaDriver
include $(BUILD_SHARED_LIBRARY)

include $(CLEAR_VARS)
LOCAL_MODULE := VuforiaEngine
LOCAL_SRC_FILES := vuforia/lib/arm64-v8a/libVuforiaEngine.so
include $(PREBUILT_SHARED_LIBRARY)

include $(CLEAR_VARS)
LOCAL_MODULE := PicoVuforiaDriver
LOCAL_SRC_FILES := driver/lib/arm64-v8a/libPicoVuforiaDriver.so
include $(PREBUILT_SHARED_LIBRARY)
