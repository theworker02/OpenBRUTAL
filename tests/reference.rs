use openbrutal::Script;
#[test]
fn reference() {
    let mut count = 0;
    for row in include_str!("reference.txt").lines() {
        let (args, want) = row.split_once(" = ").unwrap();
        let mut it = args.split_whitespace();
        let source =
            std::fs::read_to_string(format!("samples/{}.obr", it.next().unwrap())).unwrap();
        let inputs: Vec<_> = it.map(|s| s.parse().unwrap()).collect();
        let value = Script::compile(&source).unwrap().run(&inputs).unwrap();
        assert!(
            (value - want.parse::<f64>().unwrap()).abs() < 1e-10,
            "{row} got {value}"
        );
        count += 1;
    }
    assert_eq!(count, 30);
}
#[test]
fn guards() {
    assert_eq!(
        Script::compile("return 0 && (1/0) ? 2 : 4;")
            .unwrap()
            .run(&[])
            .unwrap(),
        4.
    );
    for code in [
        "return 1/0;",
        "let a=[2]; return a[1];",
        "const x=1; x=2; return x;",
        "repeat(10001){} return 1;",
        "fn f()=f(); return f();",
    ] {
        assert!(Script::compile(code).unwrap().run(&[]).is_err(), "{code}");
    }
}
