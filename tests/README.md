# Netbeast's tests

GitHub runs these on Windows and Linux after every change ([results](../../../actions/workflows/tests.yml)).

- **Linux:** `bash tests/run.sh` (needs `mono-complete python3-cryptography xvfb`)
- **Windows:** `tests\run.bat` (nothing to install)

Add part of a group's name to run only that one: `bash tests/run.sh themes`.

They use an empty settings folder of their own and never touch your Netbeast. Nothing goes to a real store: `servers/` holds a pretend GOG and a pretend Amazon that only listen on your own computer. The groups marked *(linux)* need shell scripts or those servers, so Windows leaves them out.

To add one, write `Check.That("what should be true", true or false);` in the file it belongs to, or add a new group to the list in `Check.cs`.

What these can't check, like a real sign-in or a real controller, is in [TESTED.md](../TESTED.md).
