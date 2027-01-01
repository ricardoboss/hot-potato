grammar HotPotato;

// The first syntax slice. Ownership, effects, and types are checked later.
compilationUnit : importDeclaration* topLevelDeclaration* EOF ;
importDeclaration : 'import' qualifiedName ';' ;
topLevelDeclaration : attributeList? visibility? (typeDeclaration | functionDeclaration | constantDeclaration) ;
visibility : 'public' | 'internal' | 'protected' ;
attributeList : '[' qualifiedName (',' qualifiedName)* ','? ']' ;
qualifiedName : Identifier ('.' Identifier)* ;

typeDeclaration
    : 'abstract'? 'class' Identifier genericParameters? baseClass? genericConstraintClause* '{' memberDeclaration* '}'
    | 'struct' Identifier genericParameters? interfaceBases? genericConstraintClause* '{' memberDeclaration* '}'
    | 'external' 'struct' (integerType | 'bool') interfaceBases '{' memberDeclaration* '}'
    | 'interface' Identifier genericParameters? interfaceBases? genericConstraintClause* '{' memberDeclaration* '}'
    | 'enum' Identifier genericParameters? (':' numericType)? genericConstraintClause* '{' enumCaseList? '}'
    ;
baseClass : ':' qualifiedName genericArguments? ;
interfaceBases : ':' interfaceReference (',' interfaceReference)* ;
interfaceReference : qualifiedName genericArguments? ;
memberDeclaration : attributeList? visibility? 'static'? (functionDeclaration | operatorDeclaration | constantDeclaration | propertyDeclaration | eventDeclaration | fieldDeclaration | constructorDeclaration) ;
constantDeclaration : 'const' typeRef Identifier '=' expression ';' ;
functionDeclaration
    : ('override' | 'virtual')? (typeRef | accessMode typeRef) Identifier genericParameters? '(' parameterList? ')' genericConstraintClause* block
    | 'abstract' (typeRef | accessMode typeRef) Identifier genericParameters? '(' parameterList? ')' genericConstraintClause* ';'
    | 'external' (typeRef | accessMode typeRef) Identifier genericParameters? '(' parameterList? ')' genericConstraintClause* ';'
    ;
operatorDeclaration
    : 'abstract' typeRef 'operator' operatorSymbol '(' parameterList? ')' ';'
    | typeRef 'operator' operatorSymbol '(' parameterList? ')' block
    ;
operatorSymbol : '+' | '-' | '*' | '/' | '%' | '==' | '!=' | '<' | '<=' | '>' | '>=' | '&' | '|' | '^' | '~' | '!' | shiftOperator ;
constructorDeclaration : Identifier '(' parameterList? ')' block ;
propertyDeclaration : typeRef Identifier '{' accessor+ '}' ('=' expression ';')? ;
accessor : (visibility | 'private')? ('get' | 'set' | 'init') (';' | block) ;
eventDeclaration : 'event' typeRef Identifier ';' ;
fieldDeclaration : typeRef Identifier ('=' expression)? ';' ;
enumCaseList : enumCase (',' enumCase)* ','? ;
enumCase : attributeList? Identifier ('(' parameterList? ')' | '=' expression)? ;

genericParameters : '<' genericParameter (',' genericParameter)* ','? '>' ;
genericParameter : Identifier ;
genericConstraintClause : 'where' Identifier ':' ('const' integerType | typeConstraint (',' typeConstraint)* ','?) ;
typeConstraint : 'copyable' | 'defaultable' | 'class' | 'struct' | 'enum' | qualifiedName genericArguments? ;
genericArguments : '<' genericArgument (',' genericArgument)* ','? '>' ;
genericArgument : typeRef | typedNumericLiteral | Number ;
typeRef : callableType | ordinaryType ;
ordinaryType : (numericType | 'void' | 'bool' | 'string' | 'char' | qualifiedName genericArguments?) typeSuffix* ;
callableType : attributeList? accessMode? ordinaryType callableSuffix (typeSuffix | callableSuffix)* ;
callableSuffix : 'Function' '(' callableParameterList? ')' ;
callableParameterList : callableParameter (',' callableParameter)* ','? ;
callableParameter : typeRef | accessMode typeRef ;
numericType : integerType | 'f32' | 'f64' ;
integerType : 'i8' | 'i16' | 'i32' | 'i64' | 'u8' | 'u16' | 'u32' | 'u64' ;
typeSuffix : '?' | '[' expression ']' ;
accessMode : 'move' | 'mutable' | 'borrow' 'mutable'? ;
parameterList : parameter (',' parameter)* (',' namedParameters)? ','? | namedParameters ','? ;
namedParameters : '{' parameter (',' parameter)* ','? '}' ;
parameter : (typeRef | attributeList? accessMode? typeRef) Identifier ('=' expression)? ;

block : '{' statement* '}' ;
statement
    : block
    | 'if' '(' expression ')' statement ('else' statement)?
    | 'while' '(' expression ')' statement
    | 'for' '(' forInitializer ';' forCondition ';' forUpdate ')' statement
    | 'foreach' '(' ('var' | typeRef) Identifier 'in' expression ')' statement
    | 'return' expression? ';'
    | 'yield' expression ';'
    | ('break' | 'continue') ';'
    | 'keep' '(' expression ')' block
    | 'keep' expression ';'
    | localDeclaration ';'
    | simpleStatement ';'
    ;
forInitializer : (localDeclaration | simpleStatement)? ;
forCondition : expression? ;
forUpdate : simpleStatement? ;
simpleStatement : assignmentStatement | incrementStatement | expression ;
assignmentStatement : postfixExpression assignmentOperator expression ;
incrementStatement : ('++' | '--') postfixExpression | postfixExpression ('++' | '--') ;
localDeclaration : 'const'? ('var' | typeRef) Identifier ('=' expression)? ;
expression : lambdaExpression | conditionalExpression ;
lambdaExpression : '(' lambdaParameters? ')' '=>' expression ;
lambdaParameters : lambdaParameter (',' lambdaParameter)* ','? ;
lambdaParameter : accessMode? (typeRef)? (Identifier | '_') ;

assignmentOperator
    : '=' | '+=' | '-=' | '*=' | '/=' | '%=' | '&=' | '|=' | '^='
    | {TokenStream.LT(1).StopIndex + 1 == TokenStream.LT(2).StartIndex}? ('<' '<=' | '>' '>=')
    ;
conditionalExpression : logicalOrExpression ('?' expression ':' expression)? ;
logicalOrExpression : logicalAndExpression ('||' logicalAndExpression)* ;
logicalAndExpression : bitwiseOrExpression ('&&' bitwiseOrExpression)* ;
bitwiseOrExpression : bitwiseXorExpression ('|' bitwiseXorExpression)* ;
bitwiseXorExpression : bitwiseAndExpression ('^' bitwiseAndExpression)* ;
bitwiseAndExpression : equalityExpression ('&' equalityExpression)* ;
equalityExpression : comparisonExpression (('==' | '!=' | '===' | '!==') comparisonExpression)* ;
comparisonExpression : shiftExpression (('<' | '>' | '<=' | '>=') shiftExpression)* ;
shiftExpression : additiveExpression (shiftOperator additiveExpression)* ;
// Keep angle brackets as separate lexer tokens for nested generics. A shift requires adjacency.
shiftOperator : {TokenStream.LT(1).StopIndex + 1 == TokenStream.LT(2).StartIndex}? ('<' '<' | '>' '>') ;
additiveExpression : multiplicativeExpression (('+' | '-') multiplicativeExpression)* ;
multiplicativeExpression : unaryExpression (('*' | '/' | '%') unaryExpression)* ;
unaryExpression
    : ('!' | '~' | '-' | '+' | 'try' | 'move') unaryExpression
    | 'borrow' 'mutable'? unaryExpression
    | 'mutable' unaryExpression
    | '(' castType ')' unaryExpression
    | postfixExpression
    ;
castType : numericType | 'char' ;
postfixExpression : primaryExpression postfixPart* ;
postfixPart
    : '.' Identifier
    | genericArguments? '(' argumentList? ')'
    | '[' expression ']'

    ;
argumentList : argument (',' argument)* ','? ;
argument : (Identifier ':')? expression ;
primaryExpression
    : typedNumericLiteral
    | Number | String | Character | InterpolatedString
    | 'true' | 'false' | 'null'
    | genericTypeReceiver
    | Identifier | '_'
    | '(' expression ')'
    | '[' (expression (',' expression)* ','?)? ']'
    | 'new' typeRef ('(' argumentList? ')' objectInitializer? | objectInitializer)
    | matchExpression
    | doMatchExpression
    | ifExpression
    ;
genericTypeReceiver : qualifiedName genericArguments '.' Identifier ;
typedNumericLiteral : '<' numericType '>' Number ;
objectInitializer : '{' (initializer (',' initializer)* ','?)? '}' ;
initializer : Identifier '=' expression ;
matchExpression : 'match' expression '{' matchArm (',' matchArm)* ','? '}' ;
matchArm : pattern '=>' matchBody ;
matchBody : block | 'return' expression? | expression ;
doMatchExpression : 'do' block 'match' '{' (doMatchArm (',' doMatchArm)* ','?)? '}' ;
doMatchArm : (doErrorPattern | pattern) '=>' matchBody ;
doErrorPattern : Identifier '(' typeRef (Identifier | '_') ')' ;
ifExpression : 'if' '(' expression ')' block 'else' block ;
pattern : '_' | 'null' | 'true' | 'false' | Number | String | Character | qualifiedName ('(' pattern (',' pattern)* ','? ')')? ;

Identifier : [a-zA-Z] [a-zA-Z_0-9]* | '_' [a-zA-Z_0-9]+ ;
Number : '0x' [0-9a-fA-F]+ | '0b' [01]+ | [0-9]+ ('.' [0-9]+)? ;
fragment Escape : '\\' ~[\r\n] ;
String : '"' (Escape | ~["\\\r\n])* '"' ;
Character : '\'' (Escape | ~['\\\r\n])* '\'' ;
// Preserve the complete literal token; the syntax layer validates variable-only holes and builds AST parts.
InterpolatedString : '$"' (Escape | ~["\\\r\n])* '"' ;
LineComment : '//' ~[\r\n]* -> channel(HIDDEN) ;
BlockComment : '/*' .*? '*/' -> channel(HIDDEN) ;
Whitespace : [ \t\r\n]+ -> channel(HIDDEN) ;
