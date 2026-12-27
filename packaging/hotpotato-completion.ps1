Register-ArgumentCompleter -Native -CommandName hotpotato,hotpotato.exe -ScriptBlock {
	param($wordToComplete, $commandAst, $cursorPosition)

	$start = $commandAst.CommandElements[0].Extent.EndOffset
	$length = [Math]::Max(0, $cursorPosition - $start)
	$offset = $start - $commandAst.Extent.StartOffset
	$text = $commandAst.Extent.Text
	$offset = [Math]::Min($offset, $text.Length)
	$length = [Math]::Min($length, $text.Length - $offset)
	$fragment = $text.Substring($offset, $length)
	if ($cursorPosition -gt $commandAst.Extent.EndOffset) { $fragment += ' ' }
	if ([string]::IsNullOrEmpty($fragment)) { $fragment = ' ' }
	$cli = Join-Path $PSScriptRoot 'hotpotato.exe'
	foreach ($candidate in (& $cli __complete $fragment)) {
		$completion = if ($candidate -match '\s|''') { "'" + $candidate.Replace("'", "''") + "'" } else { $candidate }
		[System.Management.Automation.CompletionResult]::new($completion, $candidate, 'ParameterValue', $candidate)
	}
}
