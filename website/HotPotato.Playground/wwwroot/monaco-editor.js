const entries = new WeakMap();
const vs = new URL('_content/BlazorMonaco/lib/monaco-editor/min/vs', document.baseURI).pathname;
let loading;

function load(keywords) {
	if (loading) return loading;
	loading = new Promise((resolve, reject) => {
		const script = document.createElement('script');
		script.src = vs + '/loader.js';
		script.onerror = reject;
		script.onload = () => {
			window.require.config({ paths: { vs } });
			window.require(['vs/editor/editor.main'], () => {
				const api = window.monaco;
				api.languages.register({ id: 'hotpotato' });
				api.languages.setLanguageConfiguration('hotpotato', {
					comments: { lineComment: '//', blockComment: ['/*', '*/'] },
					brackets: [['{', '}'], ['[', ']'], ['(', ')']],
					autoClosingPairs: [{open:'{',close:'}'},{open:'[',close:']'},{open:'(',close:')'},{open:'"',close:'"'},{open:"'",close:"'"}],
				});
				api.languages.registerCompletionItemProvider('hotpotato', {
					provideCompletionItems(model, position) {
						const word = model.getWordUntilPosition(position);
						const range = new api.Range(position.lineNumber, word.startColumn, position.lineNumber, word.endColumn);
						return { suggestions: keywords.map(label => ({ label, insertText: label, range, kind: api.languages.CompletionItemKind.Keyword })) };
					},
				});
				const theme = () => {
					const root = document.documentElement;
					const dark = root.dataset.theme === 'dark' || root.dataset.theme === 'auto' && matchMedia('(prefers-color-scheme: dark)').matches;
					const probe = document.createElement('span');
					document.body.append(probe);
					const color = name => {
						probe.style.color = 'var(' + name + ')';
						const rgb = getComputedStyle(probe).color.match(/\d+/g).slice(0, 3);
						return '#' + rgb.map(c => Number(c).toString(16).padStart(2, '0')).join('');
					};
					api.editor.defineTheme('hotpotato', { base: dark ? 'vs-dark' : 'vs', inherit: true, rules: [], colors: {
						'editor.background': color('--code'), 'editor.foreground': color('--text'),
						'editorLineNumber.foreground': color('--muted'), 'editorGutter.background': color('--code'),
						'editorError.foreground': color('--red'),
					} });
					probe.remove();
					api.editor.setTheme('hotpotato');
				};
				new MutationObserver(theme).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
				matchMedia('(prefers-color-scheme: dark)').addEventListener('change', theme);
				theme();
				resolve(api);
			}, reject);
		};
		document.head.append(script);
	});
	return loading;
}

export async function create(host, dotnet, source, keywords, standalone) {
	if (matchMedia('(pointer: coarse)').matches) return false;
	try {
		const api = await load(keywords);
		const model = api.editor.createModel(source, 'hotpotato');
		const editor = api.editor.create(host, {
			model, ariaLabel: 'Hot Potato source', theme: 'hotpotato',
			fontFamily: 'Cascadia Code, Consolas, monospace', fontSize: 14.08, lineHeight: 22,
			lineNumbers: 'on', glyphMargin: false, folding: false, minimap: { enabled: false },
			scrollBeyondLastLine: false, automaticLayout: true, padding: { top: 12, bottom: 12 },
			scrollbar: { alwaysConsumeMouseWheel: false },
			renderLineHighlight: 'none', bracketPairColorization: { enabled: false }, overviewRulerLanes: 0, wordBasedSuggestions: 'off',
			quickSuggestions: { other: true, comments: false, strings: false }, tabSize: 4, insertSpaces: true,
		});
		const decorations = editor.createDecorationsCollection();
		const resize = () => { if (!standalone) host.style.height = Math.min(550, Math.max(100, model.getLineCount() * 22 + 24)) + 'px'; };
		resize();
		let resetting = false;
		const change = model.onDidChangeContent(() => {
			resize();
			if (resetting) return;
			api.editor.setModelMarkers(model, 'hotpotato', []);
			void dotnet.invokeMethodAsync('SourceChanged', model.getValue());
		});
		entries.set(host, { api, model, editor, decorations, change, reset: value => {
			resetting = true;
			model.setValue(value);
			api.editor.setModelMarkers(model, 'hotpotato', []);
			resetting = false;
		} });
		return true;
	} catch (error) {
		console.warn('Monaco unavailable; using the lightweight editor.', error);
		return false;
	}
}

function range(entry, start, length) {
	const first = entry.model.getPositionAt(Number(start));
	const last = entry.model.getPositionAt(Number(start) + Number(length));
	return new entry.api.Range(first.lineNumber, first.column, last.lineNumber, last.column);
}

export function highlight(host, source, tokens) {
	const entry = entries.get(host);
	if (!entry || entry.model.getValue() !== source) return;
	entry.decorations.set(tokens.filter(token => token[2] !== 'plain').map(([start, length, kind]) => ({
		range: range(entry, start, length), options: { inlineClassName: 'token-' + kind },
	})));
}

export function markers(host, source, diagnostics) {
	const entry = entries.get(host);
	if (!entry || entry.model.getValue() !== source) return;
	entry.api.editor.setModelMarkers(entry.model, 'hotpotato', diagnostics.map(([start, length, code, message]) => ({
		...range(entry, start, length), code, message, severity: entry.api.MarkerSeverity.Error,
	})));
}

export function setReadOnly(host, readOnly) { entries.get(host)?.editor.updateOptions({ readOnly }); }
export function reset(host, source) { entries.get(host)?.reset(source); }
export function readSource(host) { return entries.get(host)?.model.getValue(); }
export function dispose(host) {
	const entry = entries.get(host);
	if (!entry) return;
	entry.change.dispose();
	entry.decorations.clear();
	entry.editor.dispose();
	entry.model.dispose();
	entries.delete(host);
}
