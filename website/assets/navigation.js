export function enableNavigation({ beforeReplace, afterReplace }) {
	const basePath = new URL(document.baseURI).pathname;
	const sidebar = document.querySelector('.sidebar');
	let currentPath = location.pathname;
	let pending;
	let generation = 0;

	function documentUrl(url) {
		if (url.origin !== location.origin || !url.pathname.startsWith(basePath)) return false;
		const relative = url.pathname.slice(basePath.length);
		return (relative.length === 0 && basePath !== '/') ||
			(relative.length > 0 && relative.endsWith('/') && relative !== 'playground/');
	}

	function rememberScroll() {
		history.replaceState({ ...history.state, documentation: true, scrollY: window.scrollY }, '', location.href);
	}

	function updateActive(url) {
		const overview = sidebar.querySelector('.sidebar-index a');
		if (overview && new URL(overview.href).pathname === url.pathname)
			for (const branch of sidebar.querySelectorAll('details')) branch.open = false;


		for (const link of sidebar.querySelectorAll('a[href]')) {
			const active = new URL(link.href).pathname === url.pathname;
			link.classList.toggle('active', active);
			if (active) {
				link.setAttribute('aria-current', 'page');
				for (let branch = link.closest('details'); branch; branch = branch.parentElement.closest('details'))
					branch.open = true;
			}
			else link.removeAttribute('aria-current');
		}
	}

	function revealActive() {
		const active = sidebar.querySelector('a[aria-current="page"]');
		if (!active || !sidebar.clientHeight) return;

		const viewport = sidebar.getBoundingClientRect();
		const entry = active.getBoundingClientRect();
		const top = viewport.top + sidebar.clientTop;
		const bottom = top + sidebar.clientHeight;
		if (entry.top < top) sidebar.scrollTop += entry.top - top;
		else if (entry.bottom > bottom) sidebar.scrollTop += entry.bottom - bottom;
	}

	function scrollToDocument(url, scrollY) {
		if (scrollY !== undefined) {
			window.scrollTo(0, scrollY);
			return;
		}
		const heading = url.hash && document.getElementById(decodeURIComponent(url.hash.slice(1)));
		if (heading) heading.scrollIntoView();
		else window.scrollTo(0, 0);
	}

	async function navigate(url, { push = true, scrollY } = {}) {
		const request = ++generation;
		pending?.abort();
		pending = new AbortController();
		const controller = pending;
		const oldArticle = document.querySelector('.article');
		oldArticle.setAttribute('aria-busy', 'true');
		try {
			const response = await fetch(url.href, { signal: controller.signal });
			if (!response.ok) throw new Error('Article unavailable.');
			const incoming = new DOMParser().parseFromString(await response.text(), 'text/html');
			const article = incoming.querySelector('.article');
			const incomingBase = incoming.querySelector('base')?.getAttribute('href');
			if (!article || !incomingBase || new URL(incomingBase, url).pathname !== basePath) {
				if (request === generation) location.assign(url);
				return;
			}
			if (request !== generation) return;
			if (push) rememberScroll();
			await beforeReplace(oldArticle);
			if (request !== generation) return;
			const sidebarScroll = sidebar.scrollTop;
			const nextArticle = document.adoptNode(article);
			const nextOutline = incoming.querySelector('.toc');
			const outline = document.querySelector('.toc');
			if (outline) {
				if (nextOutline) outline.replaceWith(document.adoptNode(nextOutline));
				else outline.remove();
			} else if (nextOutline) oldArticle.after(document.adoptNode(nextOutline));
			oldArticle.replaceWith(nextArticle);
			if (push) history.pushState({ documentation: true, scrollY: 0 }, '', url);
			currentPath = url.pathname;
			document.title = incoming.title;
			const description = incoming.querySelector('meta[name="description"]')?.content;
			if (description !== undefined) document.querySelector('meta[name="description"]').content = description;
			document.querySelector('.skip').href = url.pathname + '#content';
			updateActive(url);
			sidebar.scrollTop = sidebarScroll;
			revealActive();
			const search = document.querySelector('#search-dialog');
			if (search.open) search.close();
			if (matchMedia('(max-width: 600px)').matches) {
				sidebar.classList.remove('open');
				document.querySelector('.nav-toggle').setAttribute('aria-expanded', 'false');
			}
			nextArticle.tabIndex = -1;
			nextArticle.focus({ preventScroll: true });
			scrollToDocument(url, scrollY);
			afterReplace(nextArticle);
		} catch (error) {
			if (request === generation && error.name !== 'AbortError') location.assign(url);
		} finally {
			if (request === generation) oldArticle.removeAttribute('aria-busy');
		}
	}

	updateActive(new URL(location.href));
	revealActive();
	document.querySelector('.nav-toggle')?.addEventListener('click', revealActive);

	history.scrollRestoration = 'manual';
	rememberScroll();
	let scrollTimer;
	window.addEventListener('scroll', () => {
		if (location.pathname !== currentPath) return;
		clearTimeout(scrollTimer);
		scrollTimer = setTimeout(() => {
			if (location.pathname === currentPath) rememberScroll();
		}, 100);
	}, { passive: true });
	document.addEventListener('click', event => {
		if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
		const link = event.target.closest('a[href]');
		if (!link || link.hasAttribute('download') || (link.target && link.target !== '_self')) return;
		const url = new URL(link.href);
		if (!documentUrl(url) || url.pathname === location.pathname) return;
		event.preventDefault();
		void navigate(url);
	});
	window.addEventListener('popstate', event => {
		const url = new URL(location.href);
		if (url.pathname === currentPath) {
			scrollToDocument(url, event.state?.scrollY);
			return;
		}
		if (documentUrl(url)) void navigate(url, { push: false, scrollY: event.state?.scrollY ?? 0 });
		else location.reload();
	});
}
