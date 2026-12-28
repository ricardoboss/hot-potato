# Multi-file monitoring example

`monitor` is an application and `monitor-math` is its source library.

```sh
cd monitor
hotpotato build
hotpotato run Monitor.Sample
hotpotato watch --invoke Monitor.Sample --trace-protocol
```

The sample returns 1875570 (calibrated temperature, battery percentage and signal quality packed into an integer). Edit the calibration offset in `src/Measurements/Temperature.hp`, or edit the library directly, to exercise differential uploads.
