// Gear iOS audio route probe.
// Returns true when the current AVAudioSession output is Bluetooth A2DP/LE/HFP.
#import <AVFoundation/AVFoundation.h>

extern "C" bool GearAudio_IsBluetoothRoute(void)
{
    AVAudioSession* session = [AVAudioSession sharedInstance];
    AVAudioSessionRouteDescription* route = session.currentRoute;
    for (AVAudioSessionPortDescription* output in route.outputs)
    {
        NSString* type = output.portType;
        if ([type isEqualToString:AVAudioSessionPortBluetoothA2DP] ||
            [type isEqualToString:AVAudioSessionPortBluetoothLE] ||
            [type isEqualToString:AVAudioSessionPortBluetoothHFP])
        {
            return true;
        }
    }
    return false;
}
