# SMR Lab compatibility examples

The two `smr/` directories are small projections of the old and Wave 10 smoke bundles. The tests read the native bundle layout in CI. Set `WORLDSIM_SMR_TEST_FIXTURE_ROOT` to a directory containing both original bundle directories to run the same assertions against the complete inputs.

Each `rNN` identifies the entry at zero-based index `NN` in that bundle's original summary. The 27 and 9 tuples retain the configuration, planner and seed. The two selected runs also retain width and the lane and siege fields when present. The old timeline retains its first two tick, population and food samples, the newer timeline its first. The old event example retains the category of the first event. The selected newer run had no events.

The manifests retain schema, declared run count and drilldown settings. Only the exercised drilldowns are included. Empty assertion and anomaly arrays provide the reader's required file structure. They carry no assertion or anomaly counts from the original simulations. The full originals remain the source for those claims and for historical QA.
