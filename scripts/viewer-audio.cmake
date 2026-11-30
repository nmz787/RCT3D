# Called after the core target exists. The submodule stays at its upstream pin;
# only an adapter build copy receives the small audio hook patch.
function(rct3d_add_viewer_audio)
    get_target_property(viewer_sources libopenrct2 SOURCES)
    list(REMOVE_ITEM viewer_sources "${CMAKE_SOURCE_DIR}/src/rct3dviewer/Rct3DViewerAdapter.cpp")
    set_property(TARGET libopenrct2 PROPERTY SOURCES "${viewer_sources}")
    target_sources(libopenrct2 PRIVATE
        "${CMAKE_BINARY_DIR}/viewer/Rct3DViewerAdapter.cpp"
        "${RCT3D_VIEWER_ROOT}/Native/ViewerAudio.cpp"
        "${CMAKE_SOURCE_DIR}/src/openrct2-ui/SDLException.cpp"
        "${CMAKE_SOURCE_DIR}/src/openrct2-ui/ride/VehicleSounds.cpp")
    file(GLOB viewer_audio_sources "${CMAKE_SOURCE_DIR}/src/openrct2-ui/audio/*.cpp")
    target_sources(libopenrct2 PRIVATE ${viewer_audio_sources})
    target_include_directories(libopenrct2 PRIVATE
        "${RCT3D_VIEWER_ROOT}/Native" "${CMAKE_SOURCE_DIR}/src" "${CMAKE_SOURCE_DIR}/src/rct3dviewer")
    pkg_check_modules(VIEWER_AUDIO REQUIRED IMPORTED_TARGET sdl2 flac ogg vorbisfile)
    target_link_libraries(libopenrct2 PkgConfig::VIEWER_AUDIO)
endfunction()
cmake_language(DEFER CALL rct3d_add_viewer_audio)
