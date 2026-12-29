(keyword) @keyword
(builtin_type) @type.builtin
(boolean) @boolean
(null_literal) @constant.builtin
(number) @number
(string) @string
(character) @string
(interpolated_string) @string
(line_comment) @comment
(block_comment) @comment
(operator) @operator
(punctuation) @punctuation.delimiter
["(" ")" "[" "]" "{" "}"] @punctuation.bracket

; The lexical tree does not resolve symbols. Highlight visible declaration and call forms.
(_ (keyword ["class" "struct" "enum"]) @keyword . (identifier) @type)
(_ (identifier) @function . (parenthesized))

(bracketed (identifier) @attribute
    (#any-of? @attribute "EntryPoint" "NonBlocking" "Pure" "ReadOnly" "NoAlloc" "RuntimeContext" "Children" "Initialize" "Coalescing"))
