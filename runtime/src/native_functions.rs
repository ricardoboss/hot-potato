pub(crate) fn leading_zero_count(arguments: &[u64]) -> Result<Option<u64>, &'static str> {
	Ok(Some(u64::from((arguments[0] as u32).leading_zeros())))
}
