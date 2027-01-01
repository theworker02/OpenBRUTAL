use openbrutal::Script;
#[test]
fn steering() {
    let code = Script::compile(include_str!("../samples/steering.obr")).unwrap();
    let mut session = code.session();
    for n in 1..=3 {
        assert_eq!(session.step(&[1., 0., 0.]).unwrap(), n as f64 * 12.);
    }
    assert_eq!(session.get("velocity", 0), Some(36.));
    assert_eq!(session.step(&[0., 0., 1.]).unwrap(), 6.);
    for _ in 0..4 {
        assert_eq!(session.step(&[0., 0., 1.]).unwrap(), 0.);
    }
    session.reset();
    assert_eq!(session.step(&[0., 0., 0.]).unwrap(), 0.);
}
#[test]
fn failed_tick() {
    let s = Script::compile("input ok; state x=[0]; x[0]+=1; assert(ok); return x[0];").unwrap();
    let mut session = s.session();
    assert_eq!(session.step(&[1.]).unwrap(), 1.);
    assert!(session.step(&[0.]).is_err());
    assert_eq!(session.step(&[1.]).unwrap(), 2.);
    assert!(Script::compile("for(i in range(0,10001)){} return 0;")
        .unwrap()
        .run(&[])
        .is_err());
}
#[test]
fn docking_and_loops() {
    let script = Script::compile(include_str!("../samples/docking.obr")).unwrap();
    let mut s = script.session();
    for x in [2., 4., 5., 6., 7., 7.5, 8., 8.] {
        assert_eq!(s.step(&[8.]).unwrap(), x);
    }
    assert_eq!(
        Script::compile("let x=0; while(x<4){x+=1;} return x;")
            .unwrap()
            .run(&[])
            .unwrap(),
        4.
    );
    let init = Script::compile("input n; state x=1/n; return x;").unwrap();
    let mut instance = init.session();
    assert_eq!(instance.step(&[2.]).unwrap(), 0.5);
    assert_eq!(instance.step(&[0.]).unwrap(), 0.5);
}
