#pragma once
#include <memory>

namespace OpenRCT2 {
    struct Viewport;
    struct WindowBase;
    namespace Audio { struct IAudioContext; }
}
namespace OpenRCT2 { struct IContext; }

struct NativeAudioState {
    bool enabled = false;
    bool hasListener = false;
    bool muted = true;
    OpenRCT2::Viewport* viewport = nullptr;
    OpenRCT2::WindowBase* window = nullptr;
    float x = 0, y = 0, z = 0;
    float rightX = 1, rightY = 0, rightZ = 0;
};

struct ViewerAudioSession {
    OpenRCT2::IContext* engine = nullptr;
    NativeAudioState audio;
};

std::unique_ptr<OpenRCT2::Audio::IAudioContext> create_audio_context();
void initialize_audio(ViewerAudioSession& state);
void prepare_audio_tick(ViewerAudioSession& state);
void update_audio(ViewerAudioSession& state);
void detach_audio(ViewerAudioSession& state);

int set_audio_listener(ViewerAudioSession&, float x, float y, float z, float rx, float ry, float rz);

#include <cstdint>
struct Rct3DOpenRCT2Context;
extern "C" __attribute__((visibility("default"))) int32_t rct3d_openrct2_set_audio_listener(
    Rct3DOpenRCT2Context*, float x, float y, float z, float rx, float ry, float rz);
