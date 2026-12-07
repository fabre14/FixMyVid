cmake_minimum_required(VERSION 3.20)
project(FixMyVidRife LANGUAGES CXX)

set(RIFE_SOURCE "" CACHE PATH "RIFE ncnn-vulkan 20221029 source root")
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>DLL")
find_package(ncnn CONFIG REQUIRED)
if(NOT NCNN_VULKAN)
    message(FATAL_ERROR "The NCNN package must support Vulkan")
endif()

set(upstream "${RIFE_SOURCE}/src")
file(GLOB shaders CONFIGURE_DEPENDS "${upstream}/*.comp")
foreach(shader IN LISTS shaders)
    get_filename_component(name "${shader}" NAME)
    set(header "${CMAKE_CURRENT_BINARY_DIR}/${name}.hex.h")
    add_custom_command(OUTPUT "${header}"
        COMMAND "${CMAKE_COMMAND}" "-DSHADER_SRC=${shader}" "-DSHADER_COMP_HEADER=${header}"
            -P "${upstream}/generate_shader_comp_header.cmake"
        DEPENDS "${shader}" "${upstream}/generate_shader_comp_header.cmake"
        VERBATIM)
    list(APPEND headers "${header}")
endforeach()

# NCNN 20261020 uses pack1/pack4 for Vulkan. Remove the obsolete pack8 shader,
# whose GLSL types are no longer provided by this SDK.
file(READ "${upstream}/warp.cpp" warp_source)
string(FIND "${warp_source}" "    // pack8" legacy_start)
string(FIND "${warp_source}" "\n    return 0;\n}\n\nint Warp::destroy_pipeline" legacy_end)
if(legacy_start LESS 0 OR legacy_end LESS legacy_start)
    message(FATAL_ERROR "The warp source does not match the pinned RIFE release")
endif()
string(SUBSTRING "${warp_source}" 0 ${legacy_start} warp_prefix)
string(SUBSTRING "${warp_source}" ${legacy_end} -1 warp_suffix)
string(REPLACE "cmd.record_pipeline(pipeline_warp_pack8, bindings, constants, top_blob);" "return -1;"
    warp_source "${warp_prefix}${warp_suffix}")
file(CONFIGURE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/warp-compatible.cpp" CONTENT "${warp_source}" @ONLY)
add_executable(fixmyvid-rife worker.cpp "${upstream}/rife.cpp" "${CMAKE_CURRENT_BINARY_DIR}/warp-compatible.cpp" ${headers})
target_compile_features(fixmyvid-rife PRIVATE cxx_std_17)
target_include_directories(fixmyvid-rife PRIVATE "${upstream}" "${CMAKE_CURRENT_BINARY_DIR}")
target_compile_definitions(fixmyvid-rife PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(fixmyvid-rife PRIVATE ncnn)
