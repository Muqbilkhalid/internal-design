import Flutter
import UIKit

// UAT-16 (2026-12-27): iOS 27 refuses to launch apps without the UIScene lifecycle. Flutter's UIScene migration:
// Info.plist declares FlutterSceneDelegate, and plugins are registered on the implicit engine (not in launch).
@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
  }
}
