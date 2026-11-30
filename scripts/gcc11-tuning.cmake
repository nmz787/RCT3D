# GCC 11 spends minutes and >10 GiB optimizing the large GameState initializer
# at -O3. Limit this translation unit; keep release optimization elsewhere.
if(CMAKE_CXX_COMPILER_ID STREQUAL "GNU" AND CMAKE_CXX_COMPILER_VERSION VERSION_LESS "12")
    set_source_files_properties("${CMAKE_SOURCE_DIR}/src/openrct2/GameState.cpp" PROPERTIES COMPILE_OPTIONS "-O0")
endif()

if(DEFINED RCT3D_VIEWER_ROOT)
    include("${RCT3D_VIEWER_ROOT}/scripts/viewer-audio.cmake")
endif()
