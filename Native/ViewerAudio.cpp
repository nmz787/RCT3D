#include "ViewerAudio.hpp"
#include <openrct2/Context.h>
#include <openrct2/OpenRCT2.h>
#include <openrct2/Game.h>
#include <openrct2/entity/EntityList.h>
#include <stdexcept>
#include <algorithm>
#include <openrct2/GameState.h>
#include <openrct2-ui/audio/AudioContext.h>
#include <openrct2-ui/ride/VehicleSounds.h>
#include <openrct2-ui/interface/Window.h>
#include <openrct2/audio/Audio.h>
#include <openrct2/audio/AudioContext.h>
#include <openrct2/audio/AudioChannel.h>
#include <openrct2/config/Config.h>
#include <openrct2/interface/Viewport.h>
#include <openrct2/interface/WindowBase.h>
#include <openrct2/ride/Ride.h>
#include <openrct2/ride/RideAudio.h>
#include <openrct2/ride/Vehicle.h>
#include <openrct2/world/Weather.h>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <list>

namespace OpenRCT2 { extern WindowBase* gWindowAudioExclusive; }

using namespace OpenRCT2;

namespace {
struct AudioWindow final : WindowBase {};
// OpenRCT2 skips these audio calls in headless mode. Restore the flag
// before returning to the headless simulation.
struct AudioCall {
    bool previous = gOpenRCT2Headless;
    AudioCall() { gOpenRCT2Headless = false; }
    ~AudioCall() { gOpenRCT2Headless = previous; }
};
auto& windows() { return gWindowList; }
auto& viewports() { return const_cast<std::list<Viewport>&>(GetAllViewports()); }
auto& sounds_off() { return Audio::gGameSoundsOff; }

// Stop active channels on the first muted tick, then keep sound creation disabled.
void mute(ViewerAudioSession& state) {
    if (state.audio.enabled && !state.audio.muted) {
        AudioCall scope;
        sounds_off() = false;
        Audio::StopAll();
    }
    sounds_off() = true;
    state.audio.muted = true;
}
// Project the listener-to-source direction onto camera right for stereo panning.
float pan(const NativeAudioState& listener, const CoordsXYZ& position) {
    float dx = position.x - listener.x, dy = position.y - listener.y, dz = position.z - listener.z;
    float distance = std::max(1.f, std::sqrt(dx * dx + dy * dy + dz * dz));
    return std::clamp(0.5f + 0.5f * (dx * listener.rightX + dy * listener.rightY + dz * listener.rightZ) / distance, 0.f, 1.f);
}
}

// Use a dummy context when playback is disabled or SDL setup fails.
std::unique_ptr<Audio::IAudioContext> create_audio_context() {
    if (const char* setting = std::getenv("RCT3D_AUDIO"); setting && std::string_view(setting) == "0")
        return Audio::CreateDummyAudioContext();
    try { return Audio::CreateAudioContext(); }
    catch (const std::exception& error) {
        std::fprintf(stderr, "OpenRCT2 audio unavailable: %s; continuing silently.\n", error.what());
        return Audio::CreateDummyAudioContext();
    }
}

// Set up the original mixer and leave playback gated on the first listener update.
void initialize_audio(ViewerAudioSession& state) {
    if (!state.engine->GetAudioContext().GetMixer()) return;
    Audio::Init();
    Audio::InitRideSoundsAndInfo();
    state.audio.enabled = true;
    sounds_off() = true;
    std::fprintf(stderr, "OpenRCT2 SDL audio initialized.\n");
}

// Gate sound creation on an active listener and unpaused simulation.
void prepare_audio_tick(ViewerAudioSession& state) {
    if (!state.audio.enabled || !state.audio.hasListener || gGamePaused) {
        mute(state);
        return;
    }
    sounds_off() = false;
    state.audio.muted = false;
}

void update_audio(ViewerAudioSession& state) {
    prepare_audio_tick(state);
    if (state.audio.muted) return;
    AudioCall scope;
    // Let OpenRCT2 choose and update sounds, then pan vehicle channels using camera right.
    Audio::UpdateVehicleSounds();
    Weather::updateSound();
    auto& vehicles = Audio::gVehicleSoundList;
    for (auto& sound : vehicles) {
        auto* vehicle = getGameState().entities.tryGetEntity<Vehicle>(EntityId::FromUnderlying(sound.id));
        if (!vehicle) continue;
        float stereo = pan(state.audio, {vehicle->x, vehicle->y, vehicle->z});
        if (sound.trackSound.channel) sound.trackSound.channel->SetPan(stereo);
        if (sound.otherSound.channel) sound.otherSound.channel->SetPan(stereo);
    }
}

// Release the logical window and viewport before park or engine teardown.
void detach_audio(ViewerAudioSession& state) {
    mute(state);
    gMusicTrackingViewport = nullptr;
    gWindowAudioExclusive = nullptr;
    auto* window = state.audio.window;
    std::erase_if(windows(), [window](const auto& entry) { return entry.get() == window; });
    auto* viewport = state.audio.viewport;
    viewports().remove_if([viewport](const auto& entry) { return &entry == viewport; });
    state.audio.window = nullptr;
    state.audio.viewport = nullptr;
    state.audio.hasListener = false;
}

int set_audio_listener(ViewerAudioSession& state, float x, float y, float z, float rx, float ry, float rz) {
    {
        if (!state.audio.enabled) return -2;
        for (float value : {x, y, z, rx, ry, rz})
            if (!std::isfinite(value) || std::abs(value) > 100000.f) throw std::runtime_error("Invalid audio listener coordinates");
        float length = std::sqrt(rx * rx + ry * ry + rz * rz);
        if (length < 0.001f) throw std::runtime_error("Audio listener right vector has no length");
        auto& audio = state.audio;
        // Convert viewer X/Z ground coordinates to native X/Y and scale to native units.
        audio.x = x * (32.f / 3.f); audio.y = z * (32.f / 3.f); audio.z = y * (32.f / 3.f);
        audio.rightX = rx / length; audio.rightY = rz / length; audio.rightZ = ry / length;
        // The headless mixer needs a logical window and viewport for sound selection.
        if (!audio.viewport) {
            auto& viewport = viewports().emplace_back();
            viewport.width = viewport.height = 64;
            viewport.flags.set(ViewportFlag::soundOn);
            viewport.zoom = ZoomLevel{1};
            audio.viewport = &viewport;
            auto window = std::make_unique<AudioWindow>();
            window->classification = WindowClass::mainWindow;
            window->width = window->height = 64;
            window->viewport = &viewport;
            audio.window = window.get();
            windows().push_back(std::move(window));
        }
        CoordsXYZ position{static_cast<int32_t>(audio.x), static_cast<int32_t>(audio.y), static_cast<int32_t>(audio.z)};
        auto center = Translate3DTo2DWithZ(0, position);
        audio.viewport->viewPos = {center.x - audio.viewport->ViewWidth() / 2, center.y - audio.viewport->ViewHeight() / 2};
        audio.hasListener = true;
        prepare_audio_tick(state);
        return 0;
    }
}

// The audio routines use these two UI queries. Keep the pinned upstream
// implementations, without linking the rest of OpenRCT2's SDL window UI.
// Source: OpenRCT2/src/openrct2-ui/interface/Window.cpp (GPL-3.0).
namespace OpenRCT2::Ui::Windows {
WindowBase* WindowGetListening() {
    for (auto it = gWindowList.rbegin(); it != gWindowList.rend(); ++it) {
        auto& window = **it;
        if (window.flags.has(WindowFlag::dead)) continue;
        if (window.viewport && window.viewport->flags.has(ViewportFlag::soundOn)) return &window;
    }
    return nullptr;
}
WindowClass WindowGetClassification(const WindowBase& window) { return window.classification; }
}
