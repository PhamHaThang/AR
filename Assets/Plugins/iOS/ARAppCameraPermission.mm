#import <AVFoundation/AVFoundation.h>

// Native camera permission for iOS, used instead of Application.RequestUserAuthorization.
// Status values match AVAuthorizationStatus: 0 not determined, 1 restricted, 2 denied, 3 authorized.
extern "C" int ARApp_CameraAuthorizationStatus()
{
    return (int)[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
}

// Shows the system camera prompt if the user has not answered yet. Returns immediately;
// poll ARApp_CameraAuthorizationStatus until it is no longer 0.
extern "C" void ARApp_RequestCameraAccess()
{
    [AVCaptureDevice requestAccessForMediaType:AVMediaTypeVideo completionHandler:^(BOOL granted) {}];
}
