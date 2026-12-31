(keyword) @keyword
(builtin_type) @type.builtin
(boolean) @boolean
(null_literal) @constant.builtin
(number) @number
(string) @string
(character) @string
(interpolated_string) @string
(line_comment) @comment
(documentation_comment) @comment
(documentation_reference) @markup.link
(block_comment) @comment
(operator) @operator
(punctuation) @punctuation.delimiter
["(" ")" "[" "]" "{" "}"] @punctuation.bracket

; The lexical tree does not resolve symbols. Highlight visible declaration and call forms.
(_ (keyword ["class" "struct" "enum"]) @keyword . (identifier) @type)
(_ (identifier) @function . (parenthesized))

; Recognize type positions without hardcoding SDK names. Angle brackets
; are also operators, so generic references use the type-name convention.
(_ (identifier) @type . (identifier))
(_ (identifier) @type . (operator "?") . (identifier))
(_ (keyword ["class" "struct"]) . (identifier) . (punctuation ":") . (identifier) @type)
(_ (keyword "new") . (identifier) @type)
((_ (identifier) @type . (operator "<") . [(identifier) (builtin_type)])
    (#match? @type "^[A-Z]"))
((_ (operator "<") . (identifier) @type . [(operator ">") (operator "<") (punctuation ",")])
    (#match? @type "^[A-Z]"))
((_ (punctuation ",") . (identifier) @type . (operator ">"))
    (#match? @type "^[A-Z]"))

(bracketed (identifier) @attribute
    (#any-of? @attribute "EntryPoint" "NonBlocking" "Pure" "ReadOnly" "NoAlloc" "RuntimeContext" "Children" "Initialize" "Coalescing"))
