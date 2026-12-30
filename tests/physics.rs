use openbrutal::{
    physics::{render, start, step, Disk},
    Script,
};

#[test]
fn shared_replay() {
    let drive = Script::compile(include_str!("../samples/photon.obr")).unwrap();
    assert_eq!(render(&drive, 360).unwrap(), include_str!("../preview.svg"));
    assert!(render(&drive, 3601).is_err());
}

#[test]
fn head_on() {
    let mut disks = start();
    disks[0] = Disk {
        x: 200.,
        y: 200.,
        vx: 100.,
        vy: 0.,
    };
    disks[1] = Disk {
        x: 259.,
        y: 200.,
        vx: -100.,
        vy: 0.,
    };
    step(
        &mut disks,
        &Script::compile("input i; input t; return 0;").unwrap(),
        0,
    )
    .unwrap();
    assert!((disks[0].vx + 92.).abs() < 1e-8 && (disks[1].vx - 92.).abs() < 1e-8);
}
