#define DISCORDPP_IMPLEMENTATION
#include "discordpp.h"

#include <chrono>
#include <iostream>
#include <memory>
#include <mutex>
#include <queue>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

namespace {
std::mutex commandMutex;
std::queue<std::string> commands;
bool inputFinished = false;

std::vector<std::string> Split(const std::string& line) {
    std::vector<std::string> fields;
    size_t start = 0;
    while (true) {
        const auto separator = line.find('\t', start);
        fields.push_back(line.substr(start, separator == std::string::npos ? separator : separator - start));
        if (separator == std::string::npos) break;
        start = separator + 1;
    }
    return fields;
}

void ReadCommands() {
    std::string line;
    while (std::getline(std::cin, line)) {
        std::lock_guard lock(commandMutex);
        commands.push(std::move(line));
    }
    std::lock_guard lock(commandMutex);
    inputFinished = true;
}
}

int main(int argc, char** argv) {
    if (argc != 2) {
        std::cerr << "Expected Discord application ID argument.\n";
        return 2;
    }

    try {
        auto client = std::make_shared<discordpp::Client>();
        client->SetApplicationId(std::stoull(argv[1]));

        std::thread inputThread(ReadCommands);
        std::cout << "READY" << std::endl;

        bool running = true;
        while (running) {
            discordpp::RunCallbacks();

            std::queue<std::string> pending;
            {
                std::lock_guard lock(commandMutex);
                std::swap(pending, commands);
                if (inputFinished && pending.empty()) running = false;
            }

            while (!pending.empty()) {
                const auto fields = Split(pending.front());
                pending.pop();

                if (fields.size() == 1 && fields[0] == "CLEAR") {
                    client->ClearRichPresence();
                    std::cout << "CLEARED" << std::endl;
                    continue;
                }
                if (fields.size() == 1 && fields[0] == "EXIT") {
                    running = false;
                    break;
                }
                if (fields.size() != 8 || fields[0] != "SET") {
                    std::cerr << "Ignoring malformed presence command.\n";
                    continue;
                }

                discordpp::Activity activity{};
                activity.SetType(discordpp::ActivityTypes::Playing);
                activity.SetName(fields[1]);
                activity.SetDetails(fields[2]);
                activity.SetState(fields[3]);

                discordpp::ActivityAssets assets{};
                if (!fields[4].empty()) assets.SetLargeImage(fields[4]);
                if (!fields[5].empty()) assets.SetLargeText(fields[5]);
                if (!fields[6].empty()) assets.SetSmallImage(fields[6]);
                if (!fields[7].empty()) assets.SetSmallText(fields[7]);
                activity.SetAssets(assets);

                discordpp::ActivityButton portProgress{};
                portProgress.SetLabel("GTAVI Port Progress");
                portProgress.SetUrl("https://portwatch-vi.xyz/");
                activity.AddButton(portProgress);

                discordpp::ActivityButton launcherDownload{};
                launcherDownload.SetLabel("Download ViceStar Launcher");
                launcherDownload.SetUrl("https://github.com/soon");
                activity.AddButton(launcherDownload);

                client->UpdateRichPresence(std::move(activity), [](discordpp::ClientResult result) {
                    if (!result.Successful())
                        std::cerr << "Discord rejected a rich presence update.\n";
                });
                std::cout << "UPDATED" << std::endl;
            }

            std::this_thread::sleep_for(std::chrono::milliseconds(10));
        }

        client->ClearRichPresence();
        if (inputThread.joinable()) inputThread.join();
    } catch (const std::exception& error) {
        std::cerr << "Discord SDK host failed: " << error.what() << '\n';
        return 1;
    }
    return 0;
}
