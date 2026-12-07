set(upstream "${ESRGAN_SOURCE}/src")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS
    "${upstream}/realesrgan.cpp" "${upstream}/realesrgan.h")

foreach(stage IN ITEMS preproc postproc)
    set(shader "${upstream}/realesrgan_${stage}.comp")
    set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${shader}")
    file(READ "${shader}" shader_bytes HEX)
    string(REGEX REPLACE "([0-9a-f][0-9a-f])" "0x\\1," shader_bytes "${shader_bytes}")
    file(CONFIGURE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/esrgan_${stage}.h"
        CONTENT "static const unsigned char esrgan_${stage}[] = {${shader_bytes}};" @ONLY)
endforeach()

# Keep upstream tiled Vulkan inference and replace offline SPIR-V with NCNN's
# runtime compiler so shaders use the same GPU capabilities as the model.
file(READ "${upstream}/realesrgan.cpp" source)
string(FIND "${source}" "static const uint32_t realesrgan_preproc_spv_data" shader_start)
string(FIND "${source}" "RealESRGAN::RealESRGAN(" constructor_start)
string(FIND "${source}" "        if (tta_mode)" pipeline_start)
string(FIND "${source}" "    // bicubic" pipeline_end)
if(shader_start LESS 0 OR constructor_start LESS shader_start OR pipeline_start LESS constructor_start OR pipeline_end LESS pipeline_start)
    message(FATAL_ERROR "The Real-ESRGAN source must be from the documented v0.2.0 revision")
endif()
string(SUBSTRING "${source}" 0 ${shader_start} includes)
math(EXPR prefix_length "${pipeline_start} - ${constructor_start}")
string(SUBSTRING "${source}" ${constructor_start} ${prefix_length} prefix)
string(SUBSTRING "${source}" ${pipeline_end} -1 suffix)
set(source "${includes}#include \"esrgan_preproc.h\"\n#include \"esrgan_postproc.h\"\n\n${prefix}")
string(APPEND source [=[
        std::vector<uint32_t> pre, post;
        if (ncnn::compile_spirv_module(reinterpret_cast<const char*>(esrgan_preproc), sizeof(esrgan_preproc), net.opt, pre) != 0 ||
            ncnn::compile_spirv_module(reinterpret_cast<const char*>(esrgan_postproc), sizeof(esrgan_postproc), net.opt, post) != 0 ||
            realesrgan_preproc->create(pre.data(), pre.size() * sizeof(uint32_t), specializations) != 0 ||
            realesrgan_postproc->create(post.data(), post.size() * sizeof(uint32_t), specializations) != 0)
            return -1;
    }

]=])
string(APPEND source "${suffix}")
foreach(scale IN ITEMS 2 3 4)
    string(REPLACE "bicubic_${scale}x->destroy_pipeline(net.opt);"
        "if (bicubic_${scale}x) bicubic_${scale}x->destroy_pipeline(net.opt);" source "${source}")
endforeach()
foreach(load IN ITEMS param model)
    string(REPLACE "net.load_${load}(fp);\n\n        fclose(fp);"
        "if (!fp) return -1;\n        const int status = net.load_${load}(fp);\n        fclose(fp);\n        if (status != 0) return status;" source "${source}")
endforeach()
file(CONFIGURE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/realesrgan.cpp" CONTENT "${source}" @ONLY)
target_sources(fixmyvid-span PRIVATE "${CMAKE_CURRENT_BINARY_DIR}/realesrgan.cpp")
target_include_directories(fixmyvid-span PRIVATE "${upstream}" "${CMAKE_CURRENT_BINARY_DIR}")
target_compile_definitions(fixmyvid-span PRIVATE FIXMYVID_ESRGAN)
