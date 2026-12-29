use zed_extension_api::{self as zed, Result};

struct HotPotatoExtension;

impl zed::Extension for HotPotatoExtension {
	fn new() -> Self {
		Self
	}

	fn language_server_command(
		&mut self,
		_language_server_id: &zed::LanguageServerId,
		worktree: &zed::Worktree,
	) -> Result<zed::Command> {
		let command = worktree.which("hotpotato").ok_or_else(|| {
			"Hot Potato CLI not found. Install the Hot Potato toolchain and restart Zed."
				.to_string()
		})?;

		Ok(zed::Command {
			command,
			args: vec!["lsp".to_string()],
			env: worktree.shell_env(),
		})
	}
}

zed::register_extension!(HotPotatoExtension);
