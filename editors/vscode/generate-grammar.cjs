const fs = require("node:fs");
const path = require("node:path");

const source = fs.readFileSync(path.resolve(__dirname, "../../src/HotPotato.Grammar/HotPotato.g4"), "utf8");
const parser = source.split(/\r?\nIdentifier\s*:/)[0].replace(/^\s*\/\/.*$/gm, "");
const literals = [...new Set([...parser.matchAll(/'([^'\r\n]+)'/g)].map(match => match[1]))].sort();
const builtins = ["bool", "char", "string", "void", "Function", "i8", "i16", "i32", "i64", "u8", "u16", "u32", "u64", "f32", "f64"];
const reserved = new Set([...builtins, "true", "false", "null", "_"]);
const punctuation = new Set([".", ",", ";", ":", "(", ")", "[", "]", "{", "}"]);
const keywords = literals.filter(word => /^[a-zA-Z_]\w*$/.test(word) && !reserved.has(word));
const operators = literals.filter(word => !/^[a-zA-Z_]/.test(word) && !punctuation.has(word))
    .sort((left, right) => right.length - left.length);
const escape = text => [...text].map(ch => /[a-zA-Z0-9_]/.test(ch) ? ch : "\\" + ch).join("");
const words = values => "\\b(?:" + values.map(escape).join("|") + ")\\b";
const grammar = {
    "$schema": "https://raw.githubusercontent.com/martinring/tmlanguage/master/tmlanguage.json",
    name: "Hot Potato",
    scopeName: "source.hotpotato",
    patterns: [
        { name: "comment.line.documentation.hotpotato", begin: "///", end: "$", patterns: [
            { name: "variable.other.link.hotpotato", match: "(?<!\\\\)\\[[A-Za-z_]\\w*(?:\\.[A-Za-z_]\\w*)*\\](?![(:\\[])" },
        ] },
        { name: "comment.line.double-slash.hotpotato", match: "//.*$" },
        { name: "comment.block.hotpotato", begin: "/\\*", end: "\\*/" },
        { name: "string.quoted.double.interpolated.hotpotato", begin: '\\$"', end: '"|$', patterns: [
            { name: "constant.character.escape.hotpotato", match: "\\\\.|\\{\\{|\\}\\}" },
            { name: "variable.other.interpolated.hotpotato", match: "\\{[A-Za-z_]\\w*\\}" },
        ] },
        { name: "string.quoted.double.hotpotato", begin: '"', end: '"|$', patterns: [
            { name: "constant.character.escape.hotpotato", match: "\\\\." },
        ] },
        { name: "string.quoted.single.hotpotato", begin: "'", end: "'|$", patterns: [
            { name: "constant.character.escape.hotpotato", match: "\\\\." },
        ] },
        { name: "constant.numeric.hotpotato", match: "\\b(?:0x[0-9A-Fa-f]+|0b[01]+|\\d+(?:\\.\\d+)?)\\b" },
        { name: "storage.type.hotpotato", match: words(builtins) },
        { name: "constant.language.hotpotato", match: words(["true", "false", "null"]) },
        { name: "keyword.control.hotpotato", match: words(keywords) },
        { name: "keyword.operator.hotpotato", match: operators.map(escape).join("|") },
        { name: "entity.name.function.hotpotato", match: "\\b[A-Za-z_]\\w*(?=\\s*\\()" },
        { name: "entity.name.type.hotpotato", match: "\\b[A-Z][A-Za-z_0-9]*\\b" },
    ],
};
const output = JSON.stringify(grammar, null, 2) + "\n";
const target = path.join(__dirname, "syntaxes/hot-potato.tmLanguage.json");
if (process.argv.includes("--check")) {
    if (fs.readFileSync(target, "utf8") !== output)
        throw new Error("TextMate grammar is stale: run npm run generate.");
} else {
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.writeFileSync(target, output);
}
