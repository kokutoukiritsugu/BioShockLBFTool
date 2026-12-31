cmake_minimum_required(VERSION 3.10)
project(BioShockLBFTool C)

set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)

add_executable(lbf_tool
    main.c
    lbf.c
    lbf.h
)

set_target_properties(lbf_tool PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/.."
)

if(MSVC)
    target_compile_options(lbf_tool PRIVATE /W4 /D_CRT_SECURE_NO_WARNINGS)
else()
    target_compile_options(lbf_tool PRIVATE -Wall -Wextra -Wpedantic)
endif()

if(WIN32)
    target_link_libraries(lbf_tool PRIVATE shell32)
endif()
