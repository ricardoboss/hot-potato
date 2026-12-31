use crate::app_partition::AppPartition;
use hotpotato_vm::{
	deployment::{Deployment, DeploymentError, UPLOAD},
	persistent::PersistentStore,
};

pub type Store = PersistentStore<AppPartition>;

pub fn open() -> Result<Store, &'static str> {
	PersistentStore::new(AppPartition::open()?)
}

#[inline(never)]
pub fn boot(
	deployment: &mut Deployment,
	store: &mut Store,
	now: u64,
	mut diagnostic: impl FnMut(&str),
) -> Option<Vec<u8>> {
	let image = match store.load() {
		Ok(Some(image)) => image,
		Ok(None) => return None,
		Err(error) => {
			diagnostic(error);
			return None;
		},
	};
	match deployment.handle_at(UPLOAD, image, now) {
		Ok(hash) => Some(hash),
		Err(error) => {
			diagnostic(error.message());
			match store.load_previous() {
				Ok(Some(image)) => match deployment.handle_at(UPLOAD, image, now) {
					Ok(hash) => Some(hash),
					Err(error) => {
						diagnostic(error.message());
						None
					},
				},
				Ok(None) => None,
				Err(error) => {
					diagnostic(error);
					None
				},
			}
		},
	}
}

pub fn status(deployment: &Deployment, store: &mut Store) -> Result<Vec<u8>, DeploymentError> {
	let hash = |value: Option<[u8; 32]>| {
		value.map_or_else(
			|| "none".to_owned(),
			|hash| {
				hash.iter()
					.map(|byte| format!("{byte:02x}"))
					.collect::<String>()
			},
		)
	};
	Ok(format!(
		"Installed: {}\nRunning: {}",
		hash(store.fingerprint()?),
		hash(deployment.active_fingerprint())
	)
	.into_bytes())
}
