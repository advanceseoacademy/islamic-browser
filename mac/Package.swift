// swift-tools-version:5.7
import PackageDescription

let package = Package(
    name: "IslamicBrowser",
    platforms: [.macOS(.v12)],
    targets: [.executableTarget(name: "IslamicBrowser", path: "Sources")]
)
