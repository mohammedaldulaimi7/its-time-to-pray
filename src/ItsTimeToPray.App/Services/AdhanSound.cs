namespace ItsTimeToPray.App.Services;

/// <summary>
/// Turns a downloaded adhan file into something the notification platform can
/// play, and back again:
///   Android — publishes the file where the system can read it (MediaStore
///             "Notifications" on Q+; the app-specific external dir before Q,
///             which was world-readable before scoped storage) and returns a
///             content:// (or file://) URI for the notification channel.
///   Windows — returns an empty string: the toast reads the file straight from
///             AppData (ms-appdata), so nothing has to be published.
/// Failures return null — the caller keeps the previous adhan and tells the user.
/// </summary>
public static class AdhanSound
{
    /// <summary>Publishes the file; returns the sound URI, or null on failure.</summary>
    public static string? Publish(string filePath)
    {
#if ANDROID
        try
        {
            var context = Android.App.Application.Context;
            var resolver = context.ContentResolver!;
            var name = Path.GetFileName(filePath);

            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                // A content:// URI in the shared Notifications folder: exactly the
                // URI kind NotificationChannel.SetSound is guaranteed to play.
                // Column names are literals because the .NET binding does not
                // re-export MediaStore.MediaColumns' constants.
                var values = new Android.Content.ContentValues();
                values.Put("_display_name", name);
                values.Put("mime_type", "audio/mpeg");
                values.Put("relative_path", "Notifications");
                values.Put("is_pending", 1);

                var collection = Android.Provider.MediaStore.Audio.Media.GetContentUri("external_primary");
                if (collection is null)
                    return null;

                var uri = resolver.Insert(collection, values);
                if (uri is null)
                    return null;

                using (var input = File.OpenRead(filePath))
                using (var output = resolver.OpenOutputStream(uri))
                {
                    if (output is null)
                    {
                        resolver.Delete(uri, null, null);
                        return null;
                    }

                    input.CopyTo(output);
                }

                var done = new Android.Content.ContentValues();
                done.Put("is_pending", 0);
                resolver.Update(uri, done, null, null);
                return uri.ToString();
            }

            // Pre-Q: no scoped storage, so the app-specific external dir is
            // readable by the system that plays channel sounds.
            var external = context.GetExternalFilesDir(null);
            if (external is null)
                return null;

            var dir = new Java.IO.File(external, "adhans");
            dir.Mkdirs();
            var copy = new Java.IO.File(dir, name);
            File.Copy(filePath, copy.AbsolutePath, overwrite: true);
            var published = Android.Net.Uri.FromFile(copy);
            return published?.ToString();
        }
        catch
        {
            return null;
        }
#else
        _ = filePath;
        return string.Empty;
#endif
    }

    /// <summary>
    /// True when a published URI still points at a sound the system can read.
    /// Android removes files from the shared Notifications folder behind our
    /// back (system cleaners, another app) while the channel keeps the dead
    /// URI frozen in — a failure here is what makes the caller re-publish
    /// instead of leaving the channel permanently silent.
    /// </summary>
    public static bool IsAlive(string uriString)
    {
#if ANDROID
        if (string.IsNullOrEmpty(uriString))
            return false;

        try
        {
            var uri = Android.Net.Uri.Parse(uriString);
            if (uri is null)
                return false;

            var scheme = uri.Scheme;
            if (scheme == "android.resource")
                return true; // inside the installed APK: cannot disappear

            if (scheme == "file")
                return !string.IsNullOrEmpty(uri.Path) && new Java.IO.File(uri.Path!).Exists();

            if (scheme != "content")
                return false;

            // Opening the stream proves the row *and* its bytes are both
            // there — a query alone can still succeed for an entry whose
            // file has been removed underneath it.
            using var stream = Android.App.Application.Context.ContentResolver!.OpenInputStream(uri);
            if (stream is null)
                return false;
            return stream.ReadByte() >= 0;
        }
        catch
        {
            return false;
        }
#else
        // Windows reads the file straight from AppData when the toast plays,
        // so there is no published copy that could go stale.
        return true;
#endif
    }

    /// <summary>Removes a published sound (Android) — a no-op on Windows.</summary>
    public static void Unpublish(string uriString)
    {
#if ANDROID
        if (string.IsNullOrEmpty(uriString))
            return;

        try
        {
            var uri = Android.Net.Uri.Parse(uriString);
            if (uri is null)
                return;

            if (uri.Scheme == "content")
                Android.App.Application.Context.ContentResolver!.Delete(uri, null, null);
            else if (uri.Scheme == "file" && !string.IsNullOrEmpty(uri.Path))
                new Java.IO.File(uri.Path!).Delete();
        }
        catch
        {
            // Best effort: a leftover file must never break the settings.
        }
#else
        _ = uriString;
#endif
    }
}
