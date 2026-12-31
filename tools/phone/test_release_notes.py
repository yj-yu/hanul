import unittest

if __package__:
    from .release_notes import notes
else:
    from release_notes import notes


SHA = '1234567' + 'a' * 33


def uploaded(*names):
    return [{'state': 'uploaded', 'size': 1, 'name': name} for name in names]


class DownloadTests(unittest.TestCase):
    def test_keep_verified_phone_names_across_desktop_rebuilds(self):
        android = 'Heavenspire-Android-arm64-v0.4.1-85628d9.apk'
        project = 'Heavenspire-Xcode-v0.4.1-402.zip'
        windows = 'Hanul-windows-x86_64-v0.4.1-20261231-1234567.zip'
        assets = uploaded('Heavenspire-mobile-v0.4.1.sha256', android, project, windows,
                          'Hanul-windows-x86_64-v0.4.1-20261231-85628d9.zip',
                          'Heavenspire-Xcode-v0.4.1-399.zip', 'hanul-mobile-v0.4.1.mp4')
        body = notes(SHA, assets)
        for filename in (android, project, windows, 'hanul-mobile-v0.4.1.mp4'):
            self.assertIn('/download/latest/' + filename + ')', body)
        self.assertNotIn('85628d9.zip', body)
        self.assertNotIn('-399.zip', body)
        self.assertNotIn('.ipa)', body)

    def test_phone_proof_belongs_to_the_verified_mobile_version(self):
        assets = uploaded('Heavenspire-mobile-v0.5.0.sha256',
                          'Heavenspire-Android-arm64-v0.5.0-4cfb2b5.apk',
                          'phone-cpu-v0.5.0.csv', 'phone-cpu-v0.4.1.csv',
                          'hanul-phone-0.5.0.zip', 'hanul-mobile-v0.5.0.mp4')
        body = notes(SHA, assets)
        for path in ('phone-cpu-v0.5.0.csv', 'hanul-phone-0.5.0.zip', 'hanul-mobile-v0.5.0.mp4'):
            self.assertIn('/download/latest/' + path + ')', body)
        self.assertNotIn('phone-cpu-v0.4.1.csv', body)
        self.assertNotIn('chatgpt.site', body)

    def test_hide_partial_missing_and_obsolete_uploads(self):
        assets = uploaded('Heavenspire-mobile-v0.4.9.sha256',
                          'Heavenspire-Android-arm64-v0.4.9-abcdef0.apk',
                          'Heavenspire-mobile-v0.4.10.sha256',
                          'Heavenspire-Android-arm64-v0.4.10-abcdef1.apk',
                          'Heavenspire-Android-arm64-v0.5.0-abcdef2.apk')
        assets.append({'name': 'hanul-mobile-v0.4.10.mp4', 'state': 'starter', 'size': 3})
        assets.append({'name': 'hanul-phone-0.4.10.zip', 'state': 'uploaded', 'size': 0})
        body = notes(SHA, assets)
        self.assertIn('v0.4.10-abcdef1.apk', body)
        for absent in ('v0.4.9', 'v0.5.0', '.mp4)', '.zip)'):
            self.assertNotIn(absent, body)
        self.assertNotIn('releases/download', notes(SHA, []))
