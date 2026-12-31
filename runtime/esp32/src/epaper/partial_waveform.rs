// DEPG0213BN register calibration parameters, confirmed on the physical panel.
// Reference: https://github.com/ZinggJM/GxEPD2/blob/master/src/epd/GxEPD2_213_BN.cpp
// Upstream GPL-3.0 provenance: see packaging/licenses/GxEPD2-calibration.txt.
// This is the controller's 153-byte waveform register, not voltage register settings.
pub(super) const PARTIAL_WAVEFORM: [u8; 153] = {
	let mut waveform = [0; 153];

	// Five 12-byte transition groups.
	waveform[1] = 0x40;
	waveform[12] = 0x80;
	waveform[13] = 0x80;
	waveform[24] = 0x40;
	waveform[25] = 0x40;
	waveform[37] = 0x80;

	// Timing and repeat groups.
	waveform[60] = 10;
	waveform[66] = 2;
	waveform[67] = 1;
	waveform[74] = 1;

	// Frame-rate controls.
	let mut index = 144;
	while index < 150 {
		waveform[index] = 0x22;
		index += 1;
	}

	waveform
};
