import json


class Config:
    def __init__(self, config_file='config/user.json', context=None):
        self.config = None
        self.config_file = config_file
        self.context = context
        self.load_config()

    def load_config(self):
        with open(self.config_file, 'r') as file:
            self.config = json.load(file)

    def set(self, key, value):
        self.config[key] = value
        with open(self.config_file, 'w') as file:
            json.dump(self.config, file, indent=4, ensure_ascii=False)
        self.context.set_config(key, value)

    def init_all_item(self):
        return self.config
