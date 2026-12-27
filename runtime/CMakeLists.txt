cmake_minimum_required(VERSION 3.20)
project(HotPotatoRuntime LANGUAGES CXX)

add_library(hotpotato_vm STATIC
    vm/bytecode.cpp
    vm/scalar.cpp
    vm/vm.cpp
)
target_include_directories(hotpotato_vm PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/include)
target_compile_features(hotpotato_vm PUBLIC cxx_std_20)

add_executable(hotpotato-vm host/main.cpp)
target_link_libraries(hotpotato-vm PRIVATE hotpotato_vm)

if(MSVC)
    target_compile_options(hotpotato_vm PRIVATE /W4 /WX)
    target_compile_options(hotpotato-vm PRIVATE /W4 /WX)
else()
    target_compile_options(hotpotato_vm PRIVATE -Wall -Wextra -Wpedantic -Werror)
    target_compile_options(hotpotato-vm PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()

enable_testing()
add_executable(hotpotato-vm-tests tests/vm_tests.cpp)
target_link_libraries(hotpotato-vm-tests PRIVATE hotpotato_vm)
add_test(NAME vm_tests COMMAND hotpotato-vm-tests)

find_program(DOTNET_EXECUTABLE dotnet)
if(DOTNET_EXECUTABLE)
    add_test(NAME compiler_to_vm
        COMMAND ${CMAKE_COMMAND}
            -DDOTNET=${DOTNET_EXECUTABLE}
            -DVM=$<TARGET_FILE:hotpotato-vm>
            -DREPOSITORY=${CMAKE_CURRENT_SOURCE_DIR}/..
            -DOUTPUT_DIR=${CMAKE_CURRENT_BINARY_DIR}
            -P ${CMAKE_CURRENT_SOURCE_DIR}/tests/compile_and_run.cmake
    )
endif()
