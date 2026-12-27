import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';

export default defineConfig({
	integrations: [
		starlight({
			title: 'Hot Potato',
			description: 'A programming language and resident runtime for fast embedded development.',
			logo: { src: './src/assets/potato.svg' },
			favicon: '/favicon.svg',
			customCss: ['./src/styles/theme.css'],
			sidebar: [
				{ label: 'Getting started', items: [
					{ slug: 'getting-started/install' },
					{ slug: 'getting-started/first-program' },
					{ slug: 'getting-started/device' },
					{ slug: 'getting-started/projects' },
				] },
				{ label: 'Tutorials', items: [
					{ slug: 'tutorials/fibonacci' },
					{ slug: 'tutorials/scalars' },
					{ slug: 'tutorials/device-loop' },
					{ slug: 'tutorials/embedded' },
				] },
				{ label: 'Language', items: [
					{ slug: 'language/tour' },
					{ slug: 'language/numbers' },
					{ slug: 'language/types' },
					{ slug: 'language/ownership' },
					{ slug: 'language/generics-errors' },
					{ slug: 'language/effects' },
					{ slug: 'language/style' },
				] },
				{ label: 'Tools', items: [{ slug: 'tools/cli' }] },
				{ label: 'Architecture', items: [
					{ slug: 'architecture/compiler' },
					{ slug: 'architecture/runtime' },
					{ slug: 'architecture/deployment' },
				] },
				{ label: 'Reference', items: [{ slug: 'reference/status' }] },
			],
		}),
	],
});
