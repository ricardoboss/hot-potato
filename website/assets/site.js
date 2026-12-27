// Static documentation controls; the editor and execution are Razor components.
const theme = document.querySelector('#theme');
const current = localStorage.getItem('hotpotato-theme') ?? 'auto';
document.documentElement.dataset.theme = current;
theme.value = current;
theme.addEventListener('change', () => {
	document.documentElement.dataset.theme = theme.value;
	localStorage.setItem('hotpotato-theme', theme.value);
});
document.querySelector('.nav-toggle')?.addEventListener('click', () => document.querySelector('.sidebar')?.classList.toggle('open'));

const dialog = document.querySelector('#search-dialog');
const input = document.querySelector('#search');
const results = document.querySelector('#search-results');
let index;
async function search() {
	index ??= await fetch('/search.json').then(response => response.json());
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
input.addEventListener('input', search);
document.addEventListener('keydown', event => {
	if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
		event.preventDefault();
		if (!dialog.open) openSearch();
	}
});
document.querySelectorAll('pre').forEach(pre => {
	if (!pre.querySelector('code') || pre.closest('[data-playground]')) return;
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
