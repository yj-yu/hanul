// Simulator-only UI regression test. Serve game resources straight from the test bundle.
// Nothing is uploaded and there is no connection to a player's saved games.
import UIKit
import WebKit

final class LocalFiles: NSObject, WKURLSchemeHandler {
    let dir = Bundle.main.bundleURL.appendingPathComponent("Game", isDirectory: true)
    let mime = ["html":"text/html", "js":"text/javascript", "mjs":"text/javascript", "css":"text/css",
                "json":"application/json", "woff2":"font/woff2", "webp":"image/webp", "png":"image/png",
                "mp3":"audio/mpeg", "webmanifest":"application/manifest+json", "wasm":"application/wasm"]
    func webView(_ webView: WKWebView, start task: WKURLSchemeTask) {
        do {
            guard let url = task.request.url, url.host == "game", !url.pathComponents.contains("..") else {throw URLError(.badURL)}
            let src = dir.appendingPathComponent(url.path)
            guard src.standardizedFileURL.path.hasPrefix(dir.path + "/") else {throw URLError(.badURL)}
            let data = try Data(contentsOf: src)
            let type = mime[src.pathExtension] ?? "application/octet-stream"
            let headers = ["Content-Type": type, "Access-Control-Allow-Origin": "*",
                           "Content-Length":String(data.count), "Cache-Control":"no-store"]
            let response = HTTPURLResponse(url:url, statusCode:200, httpVersion:"HTTP/1.1", headerFields:headers)!
            task.didReceive(response)
            task.didReceive(data)
            task.didFinish()
        } catch {
            print("resource: \(task.request.url?.path ?? "-") \(error)")
            task.didFailWithError(error)
        }
    }
    func webView(_ webView: WKWebView, stop task: WKURLSchemeTask) {}
}

@main
final class App: UIResponder, UIApplicationDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    var window: UIWindow?
    private var web: WKWebView!
    let docs = FileManager.default.urls(for:.documentDirectory, in:.userDomainMask)[0]
    func application(_ application: UIApplication, didFinishLaunchingWithOptions options: [UIApplication.LaunchOptionsKey:Any]? = nil) -> Bool {
        let w = UIWindow(frame:UIScreen.main.bounds)
        let view = UIViewController()
        w.rootViewController = view
        window = w
        let conf = WKWebViewConfiguration()
        conf.setURLSchemeHandler(LocalFiles(), forURLScheme:"hanul")
        conf.websiteDataStore = .nonPersistent()
        conf.defaultWebpagePreferences.preferredContentMode = .mobile
        let uc = conf.userContentController
        uc.add(self,name:"proof")
        let driver = try! String(contentsOf:Bundle.main.url(forResource:"steps",withExtension:"js")!,encoding:.utf8)
        uc.addUserScript(WKUserScript(source:driver,injectionTime:.atDocumentStart,forMainFrameOnly:true))
        web = WKWebView(frame:view.view.bounds, configuration:conf)
        web.autoresizingMask = [.flexibleWidth,.flexibleHeight]
        web.scrollView.contentInsetAdjustmentBehavior = .never
        web.navigationDelegate = self
        view.view.addSubview(web)
        w.makeKeyAndVisible()
        web.load(URLRequest(url:URL(string:"hanul://game/index.html")!))
        return true
    }
    func log(_ line:String) {
        print(line); fflush(stdout)
        let file = docs.appendingPathComponent("steps.txt")
        var notes = (try? Data(contentsOf:file)) ?? Data()
        notes.append(Data((line+"\n").utf8))
        try? notes.write(to:file,options:.atomic)
    }
    func userContentController(_ uc:WKUserContentController,didReceive message:WKScriptMessage) {
        guard let body = message.body as? String else {return}
        log(body)
        if body == "size-compact" || body == "size-short" || body == "size-full" {
            let full = window!.rootViewController!.view.bounds
            let size = body == "size-compact" ? CGSize(width:320,height:568) : CGSize(width:375,height:667)
            web.frame = body == "size-full" ? full : CGRect(origin:.zero,size:size)
            web.layoutIfNeeded()
            return
        }
        if body == "PASS" || body.hasPrefix("FAILED") {
            try? body.write(to:docs.appendingPathComponent("result.txt"),atomically:true,encoding:.utf8)
            return
        }
        if body.hasPrefix("snap-") && body.allSatisfy({$0.isLetter || $0.isNumber || $0 == "-"}) {
            let config = WKSnapshotConfiguration()
            config.afterScreenUpdates = true
            config.snapshotWidth = NSNumber(value:Double(web.bounds.width)*2/Double(UIScreen.main.scale))
            web.takeSnapshot(with:config){[weak self] image,error in
                guard let self=self else {return}
                if let data=image?.pngData() {try? data.write(to:self.docs.appendingPathComponent(body+".png"),options:.atomic)}
                else { self.log("snapshot error \(String(describing: error))") }
                self.web.evaluateJavaScript("window.finishFrame()",completionHandler:nil)
            }
        }
    }
    func webView(_ webView:WKWebView,didFailProvisionalNavigation navigation:WKNavigation!,withError error:Error){
        log("Navigation error \(error)")
    }
    func webViewWebContentProcessDidTerminate(_ webView:WKWebView){log("WebKit exited early")}
}
