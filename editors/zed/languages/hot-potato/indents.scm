(block
  "{" @start
  "}"? @end) @indent

(parenthesized
  "(" @start
  ")"? @end) @indent

(bracketed
  "[" @start
  "]"? @end) @indent
