function(compile_file source destination)
    execute_process(
        COMMAND "${DOTNET}" run --project "${REPOSITORY}/src/HotPotato.Cli" -c Release -- compile "${source}" --output "${destination}"
        WORKING_DIRECTORY "${REPOSITORY}"
        RESULT_VARIABLE status
        OUTPUT_VARIABLE output
        ERROR_VARIABLE error
    )
    if(NOT status EQUAL 0)
        message(FATAL_ERROR "Compilation failed: ${output}\n${error}")
    endif()
endfunction()

function(expect image expected)
    execute_process(
        COMMAND "${VM}" "${image}" ${ARGN}
        RESULT_VARIABLE status
        OUTPUT_VARIABLE output
        ERROR_VARIABLE error
        OUTPUT_STRIP_TRAILING_WHITESPACE
    )
    if(NOT status EQUAL 0 OR NOT output STREQUAL expected)
        message(FATAL_ERROR "Expected ${expected}, got ${output}; ${error}")
    endif()
endfunction()

function(expect_fault image expected)
    execute_process(
        COMMAND "${VM}" "${image}" ${ARGN}
        RESULT_VARIABLE status
        OUTPUT_VARIABLE output
        ERROR_VARIABLE error
    )
    if(NOT status EQUAL 1 OR NOT error MATCHES "${expected}")
        message(FATAL_ERROR "Expected fault ${expected}, got ${status}; ${output}; ${error}")
    endif()
endfunction()

set(fibonacci "${OUTPUT_DIR}/Fibonacci.hpbc")
compile_file("${REPOSITORY}/examples/basics/Fibonacci.hp" "${fibonacci}")
expect("${fibonacci}" "0" Fibonacci 0)
expect("${fibonacci}" "1" Fibonacci 1)
expect("${fibonacci}" "55" Fibonacci 10)
expect("${fibonacci}" "6765" Fibonacci 20)
expect("${fibonacci}" "12586269025" Fibonacci 50)
expect("${fibonacci}" "12200160415121876738" Fibonacci 93)
expect_fault("${fibonacci}" "integer overflow" Fibonacci 94)

set(scalars "${OUTPUT_DIR}/Scalars.hpbc")
compile_file("${REPOSITORY}/runtime/tests/Scalars.hp" "${scalars}")
expect("${scalars}" "5" Add 2 3)
expect("${scalars}" "-2" Difference 3 5)
expect("${scalars}" "-128" Widen -128)
expect("${scalars}" "255" Narrow 255)
expect("${scalars}" "42" TwiceIncrement 40)
expect_fault("${scalars}" "integer overflow" Add 255 1)
expect_fault("${scalars}" "checked conversion failed" Narrow 256)
expect_fault("${scalars}" "division by zero" Divide 10 0)
