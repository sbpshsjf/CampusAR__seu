LOCAL_PATH := $(call my-dir)
include $(CLEAR_VARS)
LOCAL_MODULE := PicoVuforiaDriver
LOCAL_SRC_FILES := pico_vuforia_driver.cpp
LOCAL_C_INCLUDES := $(LOCAL_PATH)/vuforia/include
LOCAL_CPPFLAGS := -std=c++17
LOCAL_LDLIBS := -llog
include $(BUILD_SHARED_LIBRARY)
