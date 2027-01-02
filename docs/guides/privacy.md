# What it touches, and what it sends

[The guides](README.md)

## On the laptop

- It sends lighting data to the controllers its drivers know, and to nothing else. The explain mode (the
  **?** button) says of each controller on Settings › Hardware what its driver does beyond lighting the LEDs.
- It reads the embedded controller, the part of the laptop that runs the fans. It writes one thing there, on laptops
  whose keyboard has a light of one color: how bright that light is.
- It changes nothing in Windows' power, display or sleep settings.
- It connects to the internet by itself for one thing: once a day it asks whether a newer version is out, with the
  app's name and version and nothing of yours. It asks yamakoglu.com, the developer's own site, where the versions are
  now, and then the place it knows: GitHub. Settings › About switches the question off.
- A button that opens a page of the project asks yamakoglu.com first too, in the same way, so that an installed app
  still finds a page that moved. No answer, or the address the app knows: that one is used. Another address, there or
  at the daily question: the app shows you both and uses the new one only after **Confirm**. `rmfml links` shows where
  each one is now.
- Like every server, yamakoglu.com and GitHub see the IP address of the computer that asks them.
- It downloads nothing by itself. A newer version is shown with what changed; on Windows, **Download and install** there
  (or `rmfml update install`) then downloads it from the project's releases on GitHub, and installs it only if its
  SHA-256 is the one GitHub gives for the file.
- It never sends a report. To ask for support for a laptop, it shows you one: the laptop's model, the ids of its
  controllers, the keyboard you chose, what lit up and, if you mapped your lights, which light has which number - no
  name, no serial number, nothing you typed. **Open GitHub** copies it and opens the project's form in your browser,
  with the laptop's model filled in. Whether you paste it there and send the form is up to you; everybody can read it
  then.

A wrong package can put a light in the wrong place. A wrong driver can do more, which is why drivers are code that is
reviewed and built into the exe, and never loaded from a file.

## Why is yamakoglu.com asked for addresses?

It protects the links against a change of address.

For each link, the app's source code already trusts one address, and the app still asks yamakoglu.com for it. If the
answer is the address the app expects, it is used directly. If it is another one than the source code has, the app
shows it to you, asks you to check it, and uses it only if you confirm. Once you confirm where the repository is now,
its other links follow without a question.

This keeps the links valid if, for example, this repository on GitHub moves or the address of the developer's profile
changes. You can think of it as a link shortener.

## Contact

[huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)
