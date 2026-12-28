use crate::ScalarType;

/// The physical, contiguous word layout of an inline value.
#[derive(Clone, Copy, Debug)]
pub struct ValueLayout<'a> {
	words: &'a [u8],
}

impl<'a> ValueLayout<'a> {
	pub(super) fn verified(words: &'a [u8]) -> Self {
		Self { words }
	}

	pub fn len(self) -> usize {
		self.words.len()
	}

	pub fn is_empty(self) -> bool {
		self.words.is_empty()
	}

	pub fn scalar_type(self) -> Option<ScalarType> {
		match self.words {
			[] => Some(ScalarType::Void),
			[ty] => ScalarType::try_from(*ty).ok(),
			_ => None,
		}
	}

	pub fn words(self) -> impl ExactSizeIterator<Item = ScalarType> + DoubleEndedIterator + 'a {
		self.words
			.iter()
			.map(|&word| ScalarType::try_from(word).expect("verified word type"))
	}
}
