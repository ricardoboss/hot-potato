pub enum Delivery<'a, T> {
	Read(&'a T),
	Mutable(&'a mut T),
	Move(T),
}
