use super::RequestFrame;

pub enum FrameProgress {
	Pending,
	Credit { correlation_id: u32, received: u32 },
	Frame(RequestFrame),
}
