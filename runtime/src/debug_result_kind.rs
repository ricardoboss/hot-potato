use alloc::{boxed::Box, vec::Vec};

use crate::debug_result_type::DebugResultType;

pub(crate) enum DebugResultKind<'a> {
	Scalar,
	Structure(&'a str, Vec<(&'a str, DebugResultType<'a>)>),
	Enumeration(Vec<(u32, &'a str, Vec<DebugResultType<'a>>)>),
	List(Box<DebugResultType<'a>>),
	Array(usize, Box<DebugResultType<'a>>),
}
