# Windows calendars: what is actually possible

The macOS app uses EventKit to see iCloud, Google and Exchange calendars configured in macOS. Windows
has no equivalent public system-wide calendar API for an ordinary desktop app, but that does **not**
mean Windows cannot read Office calendars. The correct sources are Microsoft Graph, Outlook/M365
accounts, and published ICS feeds.

## Research summary

| Option | Status | Why it is or is not used |
| --- | --- | --- |
| `Windows.ApplicationModel.Appointments` (`AppointmentStore`) | Real WinRT API, but requires the restricted `appointmentsSystem` capability and package identity; other-app visibility is controlled per calendar by `AppointmentCalendarOtherAppReadAccess` | Not usable from Sukun's unpackaged, no-admin installer; would require a Store-approved packaged app |
| Outlook desktop COM automation | Works with **classic** Outlook only; Microsoft's current guidance for the new Outlook is Microsoft Graph / Office.js, not COM | Legacy and fragile; new Outlook removed COM interop |
| Microsoft Graph | Official cloud API for Outlook, Microsoft 365 and Exchange Online calendars (`/me/calendarView`), plus Teams presence | Used by Sukun; works for personal Microsoft accounts and work/school accounts |
| ICS / iCalendar | Universal read-only subscription format published by Google Calendar, Apple Calendar, Outlook, Fastmail, Nextcloud and many organizations | Used by Sukun; works offline after sync and needs no account registration |
| Local sensor signals | Microphone/camera, Focus/quiet hours, full-screen presentation, foreground app | Used by Sukun to stay quiet; not a calendar |

Sources: [AppointmentStore](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.appointments.appointmentstore),
[AppointmentCalendarOtherAppReadAccess](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.appointments.appointmentcalendarotherappreadaccess),
[Outlook calendar API overview](https://learn.microsoft.com/en-us/graph/outlook-calendar-concept-overview),
[New Outlook and COM guidance](https://learn.microsoft.com/en-us/answers/questions/5990219/new-outlook-for-windows-replacement-for-microsoft).

## What changed in the app

- Removed the misleading **"Calendar bridge" on/off toggle**. It was not a Windows system calendar and
  implied a capability that does not exist. ICS feeds are now read whenever one is configured.
- The Calendars page explains the actual contract: **Microsoft 365/Outlook through Graph**, or a
  **published ICS feed** from Google Calendar, Apple Calendar, Outlook or an organization.
- Microsoft 365 still connects with OAuth2 PKCE and reads Outlook calendar events + Teams presence.
- ICS feeds remain the zero-registration route for Google/Apple and for organizations that publish a
  calendar URL.
- The legacy `UseWindowsCalendar` JSON field is retained only so old preference files still load; it
  no longer controls anything.

## Setup

- **Microsoft 365 / Outlook.com**: enter an Entra application (client) ID in Calendars, connect, and
  approve the delegated calendar/presence permissions.
- **Google Calendar**: Google Calendar → Settings → *Secret address in iCal format* → paste into
  **Add ICS subscription**.
- **Apple Calendar**: share a calendar publicly (or use an iCloud calendar publish link) and add that
  `.ics` URL.

This is deliberately not a "hotfix": it removes a false system-integration claim and keeps the two
interoperable, documented paths that actually work across Windows editions.

![Calendars and sensors page](screenshots/calendars.png)
