let markReady;
export const ready = new Promise(resolve => markReady = resolve);

export function rendererReady() {
	markReady();
}

const handoffKey = 'hotpotato-playground-handoff';

function restore(target) {
	if (target.dataset.expanded !== 'true') return {};
	try {
		const state = JSON.parse(sessionStorage.getItem(handoffKey) ?? 'null');
		if (state?.path !== location.pathname) return {};
		sessionStorage.removeItem(handoffKey);
		return { initialSource: state.source, initialFunction: state.function, initialArguments: state.arguments };
	} catch {
		return {};
	}
}

async function configureWorkspace(target) {
	const workspace = target.querySelector('.workspace');
	if (!workspace) return;
	const compiler = workspace.querySelector('[data-playground-compiler]');
	const sdk = workspace.querySelector('[data-playground-sdk]');
	const status = workspace.querySelector('[data-playground-toolchain]');
	const current = { version: document.body.dataset.cliVersion, sdkVersion: document.body.dataset.sdkVersion, url: new URL('.', document.baseURI).pathname };
	status.textContent = `Compiler ${current.version} · SDK ${current.sdkVersion}`;
	let pairs = [current];
	if (document.body.dataset.versioned === 'true') {
		try {
			const response = await fetch('/versions.json');
			if (!response.ok) throw new Error('Version catalog unavailable.');
			const catalog = await response.json();
			pairs = (catalog.cli?.versions ?? []).filter(item => item.sdkVersion);
			if (!pairs.some(item => item.version === current.version)) pairs.unshift(current);
		} catch {
			// The snapshot still works when previewed on its own.
		}
	}
	const versionLabel = item => item.version + (item.prerelease ? ' (prerelease)' : '');
	for (const pair of pairs) compiler.add(new Option(versionLabel(pair), pair.version, false, pair.version === current.version));
	for (const version of new Set(pairs.map(pair => pair.sdkVersion)))
		sdk.add(new Option(version, version, false, version === current.sdkVersion));
	const switchTo = async pair => {
		if (!pair || pair.version === current.version) return;
		const destination = new URL(pair.url + 'playground/', location.origin);
		try {
			const { readSource } = await import('./monaco-editor.js');
			const source = readSource(workspace.querySelector('.monaco-host')) ?? workspace.querySelector('textarea')?.value;
			if (source === undefined) throw new Error('Editor unavailable');
			const inputs = workspace.querySelectorAll('.playground-controls input');
			sessionStorage.setItem(handoffKey, JSON.stringify({ path: destination.pathname, source, function: inputs[0].value, arguments: inputs[1].value }));
			location.assign(destination);
		} catch {
			compiler.value = current.version;
			sdk.value = current.sdkVersion;
			status.textContent = 'Could not preserve your source. Version unchanged.';
		}
	};
	compiler.addEventListener('change', () => void switchTo(pairs.find(pair => pair.version === compiler.value)));
	sdk.addEventListener('change', () => {
		const compatible = pairs.filter(pair => pair.sdkVersion === sdk.value);
		void switchTo(compatible.find(pair => pair.version === current.version) ?? compatible.find(pair => !pair.prerelease) ?? compatible[0]);
	});

	const divider = workspace.querySelector('.workspace-divider');
	let editorWidth = 50;
	const resize = value => {
		editorWidth = Math.max(25, Math.min(75, value));
		workspace.style.setProperty('--editor-width', `${editorWidth}%`);
		divider.setAttribute('aria-valuenow', String(Math.round(editorWidth)));
	};
	divider.addEventListener('pointerdown', event => divider.setPointerCapture(event.pointerId));
	divider.addEventListener('pointermove', event => {
		if (!divider.hasPointerCapture(event.pointerId)) return;
		const bounds = workspace.getBoundingClientRect();
		resize((event.clientX - bounds.left) / bounds.width * 100);
	});
	divider.addEventListener('keydown', event => {
		if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
		event.preventDefault();
		resize(editorWidth + (event.key === 'ArrowLeft' ? -5 : 5));
	});
	divider.setAttribute('aria-valuemin', '25');
	divider.setAttribute('aria-valuemax', '75');
	resize(50);
}

const components = new Map();

export async function mount(root) {
	for (const target of root.querySelectorAll('[data-playground]')) {
		if (!target.isConnected || components.has(target)) continue;
		const pending = Blazor.rootComponents.add(target, 'hotpotato-playground', {
			source: target.dataset.source,
			function: target.dataset.function,
			arguments: target.dataset.arguments ?? '',
			showControlsByDefault: target.dataset.expanded === 'true',
			...restore(target),
		});
		components.set(target, pending);
		try {
			await pending;
			if (target.isConnected && components.has(target)) await configureWorkspace(target);
		} catch (error) {
			components.delete(target);
			const notice = document.createElement('p');
			notice.textContent = 'Playground initialization failed: ' + error.message;
			target.append(notice);
		}
	}
}

export async function unmount(root) {
	for (const target of root.querySelectorAll('[data-playground]')) {
		const component = components.get(target);
		if (!component) continue;
		components.delete(target);
		try {
			await (await component).dispose();
		} catch (error) {
			console.warn('Playground disposal failed.', error);
		}
	}
}

document.addEventListener('scroll', event => {
	const editor = event.target;
	if (!(editor instanceof HTMLTextAreaElement) || !editor.closest('.source-editor')) return;
	const overlay = editor.parentElement.querySelector('.source-highlight');
	overlay.scrollTop = editor.scrollTop;
	overlay.scrollLeft = editor.scrollLeft;
}, true);
