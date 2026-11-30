// Exercise the real source-built SDL mixer with engine-selected vehicle samples.
#include "ViewerAudio.hpp"
#include <rct3dviewer/Rct3DViewerAdapter.h>
#include <openrct2/Context.h>
#include <openrct2/GameState.h>
#include <openrct2/audio/Audio.h>
#include <openrct2/audio/AudioContext.h>
#include <openrct2/audio/AudioMixer.h>
#include <openrct2/entity/EntityList.h>
#include <openrct2/ride/Vehicle.h>
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <dlfcn.h>
#include <limits>
#include <stdexcept>
#include <vector>

static void check(int status) {
    if (status) throw std::runtime_error(rct3d_openrct2_get_last_error());
}
int main() {
    Rct3DOpenRCT2Context* context = nullptr;
    try {
        const auto* rct2 = std::getenv("RCT3D_TEST_RCT2");
        check(rct3d_openrct2_initialize(std::getenv("RCT3D_TEST_DATA"), rct2, rct2, &context));
        check(rct3d_openrct2_load_park(context, std::getenv("RCT3D_TEST_PARK")));
        int paused;
        check(rct3d_openrct2_get_pause_state(context, &paused));
        if (paused) check(rct3d_openrct2_toggle_pause(context, &paused));
        auto* mixer = OpenRCT2::GetContext()->GetAudioContext().GetMixer();
        if (!mixer) throw std::runtime_error("Real SDL mixer is unavailable");
        // Test-only access to the pinned source's private mixer callback; the
        // viewer uses the public listener ABI and ordinary SDL playback only.
        using Render = void (*)(OpenRCT2::Audio::IAudioMixer*, uint8_t*, size_t);
        auto render = reinterpret_cast<Render>(dlsym(RTLD_DEFAULT,
            "_ZN8OpenRCT25Audio10AudioMixer17GetNextAudioChunkEPhm"));
        if (!render) throw std::runtime_error("Cannot inspect the SDL mixer callback");
        std::vector<int16_t> buffer(4096);
        unsigned channelFrames = 0;
        int peak = 0;
        if (rct3d_openrct2_set_audio_listener(context, std::numeric_limits<float>::quiet_NaN(), 0, 0, 1, 0, 0) != RCT3D_OPENRCT2_INVALID_ARGUMENT)
            throw std::runtime_error("Invalid listener coordinates were accepted");
        for (int tick = 0; tick < 100; ++tick) {
            const OpenRCT2::Vehicle* moving = nullptr;
            for (auto* vehicle : OpenRCT2::EntityList<OpenRCT2::Vehicle>()) {
                if (vehicle->IsHead() && vehicle->sound1_id != OpenRCT2::Audio::SoundId::null) {
                    moving = vehicle;
                    break;
                }
            }
            if (!moving) throw std::runtime_error("No sounding vehicle found");
            check(rct3d_openrct2_set_audio_listener(context,
                moving->x * 3.f / 32, moving->z * 3.f / 32 + 1.55f, moving->y * 3.f / 32, 1, 0, 0));
            check(rct3d_openrct2_advance_simulation(context));
            for (const auto& sound : OpenRCT2::Audio::gVehicleSoundList)
                if (sound.trackSound.channel || sound.otherSound.channel) ++channelFrames;
            mixer->Lock();
            render(mixer, reinterpret_cast<uint8_t*>(buffer.data()), buffer.size() * sizeof(int16_t));
            mixer->Unlock();
            for (auto sample : buffer) peak = std::max(peak, std::abs(static_cast<int>(sample)));
        }
        if (!channelFrames || peak < 10) throw std::runtime_error("No audible vehicle PCM produced");
        check(rct3d_openrct2_toggle_pause(context, &paused));
        if (!paused) throw std::runtime_error("Pause test did not pause");
        mixer->Lock();
        render(mixer, reinterpret_cast<uint8_t*>(buffer.data()), buffer.size() * sizeof(int16_t));
        mixer->Unlock();
        if (std::any_of(buffer.begin(), buffer.end(), [](auto sample) { return sample != 0; }))
            throw std::runtime_error("Paused park still produces sound");
        check(rct3d_openrct2_shutdown(context));
        context = nullptr;
        std::printf("PASS: real SDL audio, %u active channel frames, PCM peak %d, paused silence and clean shutdown\n", channelFrames, peak);
        return 0;
    } catch (const std::exception& error) {
        std::fprintf(stderr, "FAIL AUDIO: %s\n", error.what());
        if (context) rct3d_openrct2_shutdown(context);
        return 1;
    }
}
