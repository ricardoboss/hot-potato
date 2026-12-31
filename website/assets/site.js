// Static documentation controls; the editor and execution are Razor components.
const theme = document.querySelector('#theme');
const current = localStorage.getItem('hotpotato-theme') ?? 'auto';
document.documentElement.dataset.theme = current;
theme.value = current;
theme.addEventListener('change', () => {
	document.documentElement.dataset.theme = theme.value;
	localStorage.setItem('hotpotato-theme', theme.value);
});
document.querySelector('.nav-toggle')?.addEventListener('click', event => {
	const open = document.querySelector('.sidebar')?.classList.toggle('open');
	event.currentTarget.setAttribute('aria-expanded', String(open));
});

const timeExample = document.querySelector('[data-page-timestamp="true"]');
if (timeExample) {
	const timestamp = Math.floor(performance.timeOrigin);
	const year = new Date(timestamp).getUTCFullYear();
	timeExample.querySelector('.demo-result span').textContent = `Year(${timestamp})`;
	timeExample.querySelector('.demo-result code').textContent = `Ok(${year})`;
}

const exampleTabs = [...document.querySelectorAll('.demo-tabs [role="tab"]')];
function selectExample(tab) {
	for (const item of exampleTabs) {
		const selected = item === tab;
		item.setAttribute('aria-selected', String(selected));
		item.tabIndex = selected ? 0 : -1;
		document.getElementById(item.getAttribute('aria-controls')).hidden = !selected;
	}
}
for (const tab of exampleTabs) {
	tab.addEventListener('click', () => selectExample(tab));
	tab.addEventListener('keydown', event => {
		const index = exampleTabs.indexOf(tab);
		const next = event.key === 'ArrowRight' ? (index + 1) % exampleTabs.length
			: event.key === 'ArrowLeft' ? (index + exampleTabs.length - 1) % exampleTabs.length
			: event.key === 'Home' ? 0 : event.key === 'End' ? exampleTabs.length - 1 : -1;
		if (next === -1) return;
		event.preventDefault();
		selectExample(exampleTabs[next]);
		exampleTabs[next].focus();
	});
}

const dialog = document.querySelector('#search-dialog');
const input = document.querySelector('#search');
const results = document.querySelector('#search-results');
let index;
async function search() {
	index ??= await fetch(new URL('search.json', document.baseURI)).then(response => response.json());
	const query = input.value.toLowerCase().trim();
	const matches = query ? index.filter(article => (article.title + ' ' + article.description + ' ' + article.text).toLowerCase().includes(query)) : [];
	results.replaceChildren();
	for (const match of matches.slice(0, 20)) {
		const link = document.createElement('a');
		link.href = match.url;
		link.textContent = match.title;
		const description = document.createElement('small');
		description.textContent = match.description;
		link.append(description);
		results.append(link);
	}
	if (query && !matches.length) results.textContent = 'No results.';
}
function openSearch() {
	dialog.showModal();
	input.focus();
}
document.querySelector('.search-button').addEventListener('click', openSearch);
document.querySelector('#close-search').addEventListener('click', () => dialog.close());
if (!('closedBy' in HTMLDialogElement.prototype)) {
	const outside = event => {
		const bounds = dialog.getBoundingClientRect();
		return event.target === dialog && (event.clientX < bounds.left || event.clientX > bounds.right ||
			event.clientY < bounds.top || event.clientY > bounds.bottom);
	};
	let startedOutside = false;
	dialog.addEventListener('pointerdown', event => { startedOutside = outside(event); });
	dialog.addEventListener('pointerup', event => {
		if (startedOutside && outside(event)) dialog.close();
		startedOutside = false;
	});
}

input.addEventListener('input', search);
document.addEventListener('keydown', event => {
	if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
		event.preventDefault();
		if (!dialog.open) openSearch();
	}
});
function addCopyButtons(root) {
	root.querySelectorAll('pre').forEach(pre => {
		if (!pre.querySelector('code') || pre.closest('[data-playground], .hero-demo')) return;
		const button = document.createElement('button');
		button.className = 'button copy-code';
		button.textContent = 'Copy';
		button.addEventListener('click', async () => {
			await navigator.clipboard.writeText(pre.querySelector('code').textContent);
			button.textContent = 'Copied';
			setTimeout(() => button.textContent = 'Copy', 1200);
		});
		const wrapper = document.createElement('div');
		wrapper.className = 'code-wrapper';
		pre.replaceWith(wrapper);
		wrapper.append(pre, button);
	});
}

let playgroundModule;

function playgrounds() {
	playgroundModule ??= import(new URL('playground.js', document.baseURI));
	return playgroundModule;
}

async function enhance(root) {
	addCopyButtons(root);
	if (root.querySelector('[data-playground]') && document.body.dataset.blazorScript)
		await (await playgrounds()).mountPlaygrounds(root);
}

void enhance(document);
if (document.querySelector('.article')) {
	import(new URL('navigation.js', document.baseURI)).then(({ enableNavigation }) => enableNavigation({
		beforeReplace: async article => {
			if (playgroundModule) await (await playgroundModule).unmountPlaygrounds(article);
		},
		afterReplace: article => void enhance(article),
	}));
}

// Each release has its own search index and assets; only the available-version catalog is shared.
const selectors = [...document.querySelectorAll('[data-version-area]')];
if (selectors.length) {
	fetch('/versions.json').then(response => {
		if (!response.ok) throw new Error('Version catalog unavailable.');
		return response.json();
	}).then(catalog => {
		for (const select of selectors) {
			const area = select.dataset.versionArea;
			const current = select.dataset.versionCurrent;
			const versions = catalog[area]?.versions ?? [];
			select.replaceChildren();
			for (const item of versions) {
				const latest = item.version === catalog[area].latest?.version;
				const label = item.version + (item.prerelease ? ' (prerelease)' : '') + (latest ? ' · Latest' : '');
				select.add(new Option(label, item.url, false, current === item.version));
			}
			if (!versions.some(item => item.version === current))
				select.add(new Option(current, document.baseURI, true, true));
			select.addEventListener('change', async () => {
				if (!select.value) return;
				const destination = new URL(select.value, location.origin);
				const basePath = new URL(document.baseURI).pathname;
				if (location.pathname.startsWith(basePath)) {
					const relative = location.pathname.slice(basePath.length);
					if (relative) {
						const corresponding = new URL(relative, destination);
						try {
							if ((await fetch(corresponding, { method: 'HEAD' })).ok) {
								location.assign(corresponding);
								return;
							}
						} catch { /* Fall back to the version's home page. */ }
					}
				}
				location.assign(destination);
			});
		}
	}).catch(() => {
		// A snapshot can be previewed before assembly. Keep its explicit release label.
		for (const select of selectors) select.disabled = true;
	});
}
