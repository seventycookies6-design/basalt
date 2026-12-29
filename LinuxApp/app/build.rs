//! Gives the Windows program its icon, name and version.

fn main() {
    println!("cargo::rerun-if-changed=../../DesktopApp/Assets");
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") {
        return;
    }
    let mut about = winresource::WindowsResource::new();
    about
        .set_icon("../../DesktopApp/Assets/FlowShield.ico")
        .set("ProductName", "Basalt")
        .set("FileDescription", "Basalt preview");
    if let Err(e) = about.compile() {
        println!("cargo::warning=The program has no icon: {e}");
    }
}
