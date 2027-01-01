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
#[test]
fn sweep() {
    use openbrutal::physics::sweep;
    assert_eq!(
        sweep([-10., 0.], [20., 0.], 2.).unwrap(),
        Some((0.4, [-1., 0.]))
    );
    assert_eq!(
        sweep([1., 0.], [-5., 0.], 2.).unwrap(),
        Some((0., [1., 0.]))
    );
    for (p, v) in [
        ([1., 0.], [2., 0.]),
        ([-10., 2.], [20., 0.]),
        ([-5., 0.], [1., 0.]),
        ([1., 0.], [0., 0.]),
    ] {
        assert!(sweep(p, v, 2.).unwrap().is_none());
    }
    assert!(sweep([0., 0.], [1., 0.], 0.).is_err());
}
