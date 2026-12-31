const fs = require("node:fs");
const path = require("node:path");

// Read parser literals from the compiler grammar; Tree-sitter owns only the
// edit-tolerant lexical tree. The compiler remains the syntax authority.
const source = fs.readFileSync(path.resolve(__dirname, "../../../src/HotPotato.Grammar/HotPotato.g4"), "utf8");
const parser = source.split(/\r?\nIdentifier\s*:/)[0].replace(/^\s*\/\/.*$/gm, "");
const literals = [...new Set([...parser.matchAll(/'([^'\r\n]+)'/g)].map(match => match[1]))].sort();
const builtins = ["bool", "char", "string", "void", "Function", "i8", "i16", "i32", "i64", "u8", "u16", "u32", "u64", "f32", "f64"];
const booleans = ["true", "false"];
const reserved = new Set([...builtins, ...booleans, "null", "_"]);
const punctuation = [".", ",", ";", ":"];
const brackets = ["(", ")", "[", "]", "{", "}"];
const keywords = literals.filter(word => /^[a-zA-Z_][a-zA-Z_0-9]*$/.test(word) && !reserved.has(word));
const operators = literals.filter(word => !/^[a-zA-Z_]/.test(word) && !punctuation.includes(word) && !brackets.includes(word));

module.exports = grammar({
    name: "hot_potato",
    extras: $ => [/\s/],
    word: $ => $.identifier,
    rules: {
        source_file: $ => repeat($._element),
        _element: $ => choice(
            $.keyword, $.builtin_type, $.boolean, $.null_literal,
            $.identifier, $.number, $.string, $.character, $.interpolated_string,
            $.documentation_comment, $.line_comment, $.block_comment, $.operator, $.punctuation,
            $.block, $.parenthesized, $.bracketed
        ),
        block: $ => seq("{", repeat($._element), "}"),
        parenthesized: $ => seq("(", repeat($._element), ")"),
        bracketed: $ => seq("[", repeat($._element), "]"),
        keyword: _ => choice(...keywords),
        builtin_type: _ => choice(...builtins),
        boolean: _ => choice(...booleans),
        null_literal: _ => "null",
        identifier: _ => /[a-zA-Z_][a-zA-Z_0-9]*/,
        number: _ => token(choice(/0x[0-9a-fA-F]+/, /0b[01]+/, /[0-9]+(\.[0-9]+)?/)),
        string: _ => token(seq('"', repeat(choice(/[^"\\\r\n]+/, /\\[^\r\n]/)), '"')),
        character: _ => token(seq("'", repeat(choice(/[^'\\\r\n]+/, /\\[^\r\n]/)), "'")),
        interpolated_string: _ => token(seq('$"', repeat(choice(/[^"\\\r\n]+/, /\\[^\r\n]/)), '"')),
        documentation_comment: $ => seq(
            token(prec(4, "///")),
            repeat(choice($.documentation_reference, $._documentation_markdown, $._documentation_text))
        ),
        documentation_reference: _ => token.immediate(prec(2, /\[[a-zA-Z_]\w*(\.[a-zA-Z_]\w*)*\]/)),
        // Keep ordinary Markdown links, escapes, and inline code in the comment style.
        _documentation_markdown: _ => token.immediate(prec(3, choice(
            /\[[^\]\r\n]*\](\([^\r\n)]*\)|\[[^\]\r\n]*\]|:)/,
            /\\[^\r\n]/,
            /`[^`\r\n]*`/
        ))),
        _documentation_text: _ => token.immediate(prec(1, choice(/[^\x5c\x5b\x60\r\n]+/, /[\x5c\x5b\x60]/))),
        line_comment: _ => token(/\/\/[^\r\n]*/),
        block_comment: _ => token(/\/\*[^*]*\*+([^/*][^*]*\*+)*\//),
        operator: _ => choice(...operators),
        punctuation: _ => choice(...punctuation),
    }
});
