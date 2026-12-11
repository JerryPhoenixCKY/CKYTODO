import AppKit

let application = NSApplication.shared
let host = MacHost()
application.delegate = host
application.setActivationPolicy(host.testing ? .accessory : .regular)
application.run()
